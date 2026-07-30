from __future__ import annotations

import os
import uuid
import json
from dataclasses import dataclass
from pathlib import Path

import httpx
import numpy as np
from fastapi import FastAPI, HTTPException, Query, Response
from pydantic import BaseModel

from .matplot_contract import build_matplotagent_grid_package
from .matplot_gateway import MatPlotAgentGateway
from .models import (
    FacetGridRequest,
    IntentResolution,
    IntentResolutionRequest,
    VolumeManifest,
)
from .preview_renderer import render_preview_atlas
from .raw_reader import RawVolumeReader, validate_manifest_files
from .snapshot_store import SnapshotStore


WORKSPACE_ROOT = Path(__file__).resolve().parents[2]
DEFAULT_DATASET_ROOT = WORKSPACE_ROOT / "datasets"
JOB_ROOT = Path(
    os.getenv(
        "S4D_JOB_ROOT",
        str(WORKSPACE_ROOT / ".runtime" / "s4d-analysis" / "jobs"),
    )
)
MATPLOT_URL = os.getenv("S4D_MATPLOT_URL", "http://127.0.0.1:8010")
SNAPSHOT_ROOT = Path(
    os.getenv(
        "S4D_SNAPSHOT_ROOT",
        str(WORKSPACE_ROOT / ".runtime" / "s4d-analysis" / "snapshots"),
    )
)


@dataclass(frozen=True)
class SubmittedJob:
    remote_job_id: str
    snapshot_id: str


_submitted_jobs: dict[str, SubmittedJob] = {}
snapshot_store = SnapshotStore(SNAPSHOT_ROOT)

app = FastAPI(title="S4D Canvas Analysis Service", version="0.1.0")


class ValidationRequest(BaseModel):
    verifyHashes: bool = False


_INTENT_RULES: tuple[tuple[str, str, tuple[str, ...]], ...] = (
    (
        "find_anomalies",
        "FIND ANOMALIES",
        (
            "anomaly", "anomalies", "outlier", "outliers", "extreme", "hotspot",
            "异常", "离群", "极值", "热点",
        ),
    ),
    (
        "determine_range",
        "DETERMINE RANGE",
        (
            "range", "minimum", "maximum", "min ", "max ", "bounds",
            "范围", "区间", "最大", "最小", "上下限",
        ),
    ),
    (
        "characterize_trend",
        "CHARACTERIZE TREND",
        (
            "trend", "change over time", "increase", "decrease", "evolution",
            "趋势", "随时间", "变化", "上升", "下降", "演变",
        ),
    ),
    (
        "correlate",
        "CORRELATE",
        (
            "correlation", "correlate", "relationship", "association",
            "相关", "关系", "关联",
        ),
    ),
    (
        "cluster",
        "CLUSTER",
        (
            "cluster", "group similar", "pattern groups",
            "聚类", "分组", "相似模式",
        ),
    ),
    (
        "characterize_distribution",
        "CHARACTERIZE DISTRIBUTION",
        (
            "distribution", "compare", "spatial pattern", "where", "spread",
            "分布", "比较", "空间格局", "哪里", "扩散",
        ),
    ),
)


def resolve_intent_text(request: IntentResolutionRequest) -> IntentResolution:
    """Resolve free text to one validated Amar-style analytic task.

    This deterministic resolver is deliberately kept behind the service API so
    an LLM resolver can replace it later without changing the Unity contract.
    Ambiguous text falls back to distribution comparison and is explicitly
    marked as a fallback for user confirmation.
    """
    text = " ".join(request.text.strip().split())
    folded = text.casefold()
    matches: list[tuple[int, int, str, str]] = []
    for priority, (task, label, keywords) in enumerate(_INTENT_RULES):
        score = sum(1 for keyword in keywords if keyword.casefold() in folded)
        if score:
            matches.append((score, -priority, task, label))
    if matches:
        score, _, task, label = max(matches)
        used_fallback = False
        confidence = min(0.98, 0.68 + 0.10 * (score - 1))
    else:
        task = "characterize_distribution"
        label = "CHARACTERIZE DISTRIBUTION"
        used_fallback = True
        confidence = 0.45

    variable = request.variableDisplayName or request.variableId or "the selected variable"
    unit_suffix = f" ({request.unit})" if request.unit else ""
    focus = f"{variable}{unit_suffix} across every Time x Depth cell"
    normalized = (
        f"{label.title()}: {text}. Compare all cells with identical spatial "
        "encoding, missing-value handling, and one shared color scale."
    )
    return IntentResolution(
        rawText=text,
        analyticTask=task,
        displayLabel=label,
        focus=focus,
        confidence=confidence,
        usedFallback=used_fallback,
        normalizedInstruction=normalized,
    )


def manifest_registry() -> dict[str, Path]:
    root = Path(os.getenv("S4D_DATASET_ROOT", str(DEFAULT_DATASET_ROOT)))
    registry: dict[str, Path] = {}
    if not root.is_dir():
        return registry
    for path in root.glob("*/manifest.json"):
        try:
            manifest = VolumeManifest.load(path)
        except Exception:
            continue
        registry[manifest.datasetId] = path.resolve()
    return registry


def require_manifest(dataset_id: str) -> Path:
    path = manifest_registry().get(dataset_id)
    if path is None:
        raise HTTPException(status_code=404, detail=f"Unknown dataset: {dataset_id}")
    return path


@app.get("/health")
def health() -> dict[str, object]:
    return {
        "status": "ok",
        "datasets": len(manifest_registry()),
        "matplotAgentRequired": True,
    }


@app.get("/datasets")
def datasets() -> list[dict[str, object]]:
    result = []
    for path in manifest_registry().values():
        manifest = VolumeManifest.load(path)
        result.append(
            {
                "datasetId": manifest.datasetId,
                "datasetVersion": manifest.datasetVersion,
                "variables": list(manifest.variables),
                "dimensions": manifest.dimensions.model_dump(),
                "valueSemantics": {
                    key: value.valueSemantics
                    for key, value in manifest.variables.items()
                },
            }
        )
    return result


@app.get("/datasets/resolve")
def resolve_dataset(
    variable: str = Query(min_length=1),
    x: int = Query(gt=0),
    y: int = Query(gt=0),
    z: int = Query(gt=0),
    time_count: int = Query(alias="timeCount", gt=0),
) -> dict[str, object]:
    """Match Unity's locally opened RAW series to a validated manifest entry."""
    candidates: list[dict[str, object]] = []
    requested = variable.casefold()
    for path in manifest_registry().values():
        manifest = VolumeManifest.load(path)
        if (
            manifest.dimensions.x != x
            or manifest.dimensions.y != y
            or manifest.dimensions.z != z
        ):
            continue
        for variable_id, series in manifest.variables.items():
            if len(series.frames) != time_count:
                continue
            if requested not in {
                variable_id.casefold(),
                series.displayName.casefold(),
            }:
                continue
            candidates.append(
                {
                    "datasetId": manifest.datasetId,
                    "datasetVersion": manifest.datasetVersion,
                    "variableId": variable_id,
                    "displayName": series.displayName,
                    "unit": series.unit,
                    "valueSemantics": series.valueSemantics,
                }
            )
    if not candidates:
        raise HTTPException(
            status_code=404,
            detail=(
                f"No validated manifest matches variable={variable!r}, "
                f"shape={x}x{y}x{z}, timeCount={time_count}"
            ),
        )
    if len(candidates) > 1:
        raise HTTPException(
            status_code=409,
            detail={"message": "Dataset match is ambiguous", "candidates": candidates},
        )
    return candidates[0]


@app.get("/datasets/{dataset_id}/manifest")
def dataset_manifest(dataset_id: str) -> dict[str, object]:
    return VolumeManifest.load(require_manifest(dataset_id)).model_dump(mode="json")


@app.post("/datasets/{dataset_id}/validate")
def validate_dataset(
    dataset_id: str,
    request: ValidationRequest,
) -> dict[str, object]:
    report = validate_manifest_files(
        require_manifest(dataset_id),
        verify_hashes=request.verifyHashes,
    )
    return report.model_dump()


@app.post("/analysis/resolve-intent", response_model=IntentResolution)
def resolve_analysis_intent(
    request: IntentResolutionRequest,
) -> IntentResolution:
    return resolve_intent_text(request)


@app.post("/analysis/prepare-matplot-job")
def prepare_matplot_job(request: FacetGridRequest) -> dict[str, object]:
    """Build the numeric grid and one mandatory grid-level MatPlotAgent package."""
    manifest_path = require_manifest(request.datasetId)
    try:
        result = RawVolumeReader(manifest_path).materialize_grid(request)
        job_id = uuid.uuid4().hex
        package = build_matplotagent_grid_package(JOB_ROOT / job_id, request, result)
    except (KeyError, OSError, ValueError) as exc:
        raise HTTPException(status_code=422, detail=str(exc)) from exc
    return {
        "jobId": job_id,
        "status": "prepared_for_matplotagent",
        "matplotAgentRequired": True,
        "dataCsv": str(package.data_csv),
        "contractJson": str(package.contract_json),
        "promptText": str(package.prompt_txt),
        "sharedScale": {
            "minimum": result.shared_minimum,
            "maximum": result.shared_maximum,
            "unit": result.unit,
        },
        "cells": [
            {
                "cellId": cell.cell_id,
                "validFraction": cell.valid_fraction,
                "framesUsed": list(cell.frames_used),
                "depthIndices": list(cell.depth_indices),
            }
            for cell in result.cells
        ],
    }


@app.post("/analysis/preview-atlas")
def preview_atlas(request: FacetGridRequest) -> Response:
    """Return the same interval means as the final Grid, without invoking MatPlotAgent."""
    manifest_path = require_manifest(request.datasetId)
    try:
        result = RawVolumeReader(manifest_path).materialize_grid(request)
        content = render_preview_atlas(
            result,
            column_count=len(request.timeBuckets),
            row_count=len(request.depthBuckets),
        )
    except (KeyError, OSError, ValueError) as exc:
        raise HTTPException(status_code=422, detail=str(exc)) from exc
    return Response(
        content=content,
        media_type="image/png",
        headers={
            "X-S4D-Aggregation": "valid-value-mean",
            "X-S4D-Scale-Min": str(result.shared_minimum),
            "X-S4D-Scale-Max": str(result.shared_maximum),
        },
    )


@app.post("/analysis/materialize")
def materialize(request: FacetGridRequest) -> dict[str, object]:
    """Prepare the complete Grid and submit it to mandatory MatPlotAgent."""
    manifest_path = require_manifest(request.datasetId)
    local_job_id = uuid.uuid4().hex
    try:
        result = RawVolumeReader(manifest_path).materialize_grid(request)
        package = build_matplotagent_grid_package(
            JOB_ROOT / local_job_id, request, result
        )
        submitted = MatPlotAgentGateway(MATPLOT_URL).submit(package)
    except httpx.HTTPError as exc:
        raise HTTPException(
            status_code=503,
            detail=f"MatPlotAgent is unavailable or rejected the Grid: {exc}",
        ) from exc
    except (KeyError, OSError, RuntimeError, ValueError) as exc:
        raise HTTPException(status_code=422, detail=str(exc)) from exc
    snapshot_id = uuid.uuid4().hex
    snapshot_store.create(
        snapshot_id,
        manifest_path,
        request,
        result,
        local_job_id,
        submitted.job_id,
    )
    job = SubmittedJob(submitted.job_id, snapshot_id)
    _submitted_jobs[local_job_id] = job
    job_path = JOB_ROOT / local_job_id / "s4d_job.json"
    job_path.parent.mkdir(parents=True, exist_ok=True)
    job_path.write_text(
        json.dumps(
            {
                "jobId": local_job_id,
                "remoteJobId": submitted.job_id,
                "snapshotId": snapshot_id,
            },
            indent=2,
        )
        + "\n",
        encoding="utf-8",
    )
    return {
        "jobId": local_job_id,
        "matplotAgentJobId": submitted.job_id,
        "snapshotId": snapshot_id,
        "status": "submitted_to_matplotagent",
        "statusUrl": f"/jobs/{local_job_id}",
        "sharedScale": {
            "minimum": result.shared_minimum,
            "maximum": result.shared_maximum,
            "unit": result.unit,
        },
    }


def require_submitted_job(job_id: str) -> SubmittedJob:
    submitted = _submitted_jobs.get(job_id)
    if submitted is not None:
        return submitted
    job_path = JOB_ROOT / job_id / "s4d_job.json"
    if job_path.is_file():
        payload = json.loads(job_path.read_text(encoding="utf-8"))
        submitted = SubmittedJob(
            remote_job_id=str(payload["remoteJobId"]),
            snapshot_id=str(payload["snapshotId"]),
        )
        _submitted_jobs[job_id] = submitted
        return submitted
    if submitted is None:
        raise HTTPException(status_code=404, detail=f"Unknown analysis job: {job_id}")
    return submitted


@app.get("/jobs/{job_id}")
def job_status(job_id: str) -> dict[str, object]:
    submitted = require_submitted_job(job_id)
    try:
        remote = MatPlotAgentGateway(MATPLOT_URL).status(submitted.remote_job_id)
    except httpx.HTTPError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    status = str(remote.get("status", "")).lower()
    if status == "completed":
        snapshot_store.set_status(submitted.snapshot_id, "completed")
    elif status == "failed":
        snapshot_store.set_status(
            submitted.snapshot_id,
            "failed",
            str(remote.get("error", "MatPlotAgent generation failed")),
        )
    return {
        "jobId": job_id,
        "matplotAgentJobId": submitted.remote_job_id,
        "snapshotId": submitted.snapshot_id,
        **remote,
    }


@app.get("/jobs/{job_id}/panel")
def job_panel(job_id: str) -> Response:
    submitted = require_submitted_job(job_id)
    try:
        content, content_type = MatPlotAgentGateway(MATPLOT_URL).artifact(
            submitted.remote_job_id, "image"
        )
    except httpx.HTTPError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    return Response(content=content, media_type=content_type)


@app.get("/jobs/{job_id}/chart-result")
def job_chart_result(job_id: str) -> Response:
    submitted = require_submitted_job(job_id)
    try:
        content, content_type = MatPlotAgentGateway(MATPLOT_URL).artifact(
            submitted.remote_job_id, "metadata"
        )
    except httpx.HTTPError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    return Response(content=content, media_type=content_type)


@app.get("/snapshots/{snapshot_id}")
def snapshot(snapshot_id: str) -> dict[str, object]:
    try:
        return snapshot_store.get(snapshot_id)
    except FileNotFoundError as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc


@app.get("/snapshots/{snapshot_id}/cells/{cell_id}/aggregate-volume")
def snapshot_aggregate_volume(snapshot_id: str, cell_id: str) -> Response:
    try:
        values, cell = snapshot_store.aggregate_volume(snapshot_id, cell_id)
    except FileNotFoundError as exc:
        raise HTTPException(status_code=404, detail=str(exc)) from exc
    except (KeyError, OSError, ValueError) as exc:
        raise HTTPException(status_code=409, detail=str(exc)) from exc
    finite = values[np.isfinite(values)]
    if finite.size == 0:
        raise HTTPException(status_code=422, detail="Ground volume contains no valid values")
    contiguous = np.ascontiguousarray(values, dtype="<f4")
    z, y, x = contiguous.shape
    return Response(
        content=contiguous.tobytes(order="C"),
        media_type="application/vnd.s4d.volume-f32",
        headers={
            "X-S4D-Dim-X": str(x),
            "X-S4D-Dim-Y": str(y),
            "X-S4D-Dim-Z": str(z),
            "X-S4D-Depth-Indices": ",".join(
                str(index) for index in cell["depthIndices"]
            ),
            "X-S4D-Min": str(float(finite.min())),
            "X-S4D-Max": str(float(finite.max())),
            "X-S4D-Missing": "NaN",
        },
    )
