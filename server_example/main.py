from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

from fastapi import FastAPI
from pydantic import BaseModel


REPO_ROOT = Path(__file__).resolve().parents[1]
UNITY_RAW_DATA = REPO_ROOT / "DataTransformationModule" / "UnityRawData"

app = FastAPI(title="VolumeSTCube JSON Spec Server")


class VolumeSTCubeSpecRequest(BaseModel):
    viewId: str = "server_view"
    datasetName: str = "volume_stcube_dataset"
    dataMode: str = "rawFiles"
    csvFile: Optional[str] = None
    csvColumns: Optional[Dict[str, str]] = None
    rawFiles: Optional[List[str]] = None
    iniFiles: Optional[List[str]] = None
    points: Optional[List[Dict[str, float]]] = None
    render: Optional[Dict[str, Any]] = None
    transform: Optional[Dict[str, Any]] = None
    filters: Optional[Dict[str, Any]] = None
    pointGrid: Optional[Dict[str, Any]] = None


def find_example_files() -> Tuple[List[str], List[str]]:
    raw_files = sorted(UNITY_RAW_DATA.glob("*.raw"))
    if not raw_files:
        return [], []

    raw = raw_files[0]
    ini_candidates = [Path(str(raw) + ".ini"), raw.with_suffix(raw.suffix + ".ini"), raw.with_suffix(".ini")]
    ini = next((path for path in ini_candidates if path.exists()), None)
    return [str(raw)], [str(ini)] if ini else []


def make_spec(
    view_id: str,
    dataset_name: str,
    data_mode: str,
    csv_file: Optional[str],
    csv_columns: Optional[Dict[str, str]],
    raw_files: List[str],
    ini_files: List[str],
    points: Optional[List[Dict[str, float]]] = None,
    render: Optional[Dict[str, Any]] = None,
    transform: Optional[Dict[str, Any]] = None,
    filters: Optional[Dict[str, Any]] = None,
    point_grid: Optional[Dict[str, Any]] = None,
) -> Dict[str, Any]:
    spec = {
        "viewType": "VolumeSTCube",
        "viewId": view_id,
        "datasetName": dataset_name,
        "dataMode": data_mode,
        "csvFile": csv_file,
        "csvColumns": csv_columns,
        "rawFiles": raw_files,
        "iniFiles": ini_files,
        "render": render
        or {
            "mode": "Volume",
            "showBoundingBox": True,
            "showTimeAxis": True,
            "enableInteraction": True,
            "opacity": 1.0,
        },
        "transform": transform
        or {
            "position": [0, 0, 0],
            "rotation": [0, 0, 0],
            "scale": [1, 1, 1],
        },
        "filters": filters
        or {
            "timeMin": 0.0,
            "timeMax": 1.0,
            "variableMin": 0.0,
            "variableMax": 1.0,
        },
    }

    if points is not None:
        spec["points"] = points
    if point_grid is not None:
        spec["pointGrid"] = point_grid

    return spec


@app.get("/api/volumestcube/example")
def example_spec() -> Dict[str, Any]:
    raw_files, ini_files = find_example_files()
    return make_spec(
        view_id="fastapi_example_view",
        dataset_name="fastapi_example_dataset",
        data_mode="rawFiles",
        csv_file=None,
        csv_columns=None,
        raw_files=raw_files,
        ini_files=ini_files,
    )


@app.post("/api/volumestcube/spec")
def create_spec(request: VolumeSTCubeSpecRequest) -> Dict[str, Any]:
    if request.dataMode == "pointData":
        return make_spec(
            view_id=request.viewId,
            dataset_name=request.datasetName,
            data_mode="pointData",
            csv_file=request.csvFile,
            csv_columns=request.csvColumns,
            raw_files=[],
            ini_files=[],
            points=request.points or [],
            render=request.render or {"mode": "Volume", "opacity": 1.0},
            transform=request.transform,
            filters=request.filters,
            point_grid=request.pointGrid or {"dimX": 64, "dimY": 64, "dimT": 32, "splatRadius": 2},
        )

    raw_files = request.rawFiles
    ini_files = request.iniFiles
    if not raw_files:
        raw_files, discovered_ini = find_example_files()
        ini_files = ini_files or discovered_ini

    return make_spec(
        view_id=request.viewId,
        dataset_name=request.datasetName,
        data_mode="rawFiles",
        csv_file=None,
        csv_columns=None,
        raw_files=raw_files or [],
        ini_files=ini_files or [],
        render=request.render,
        transform=request.transform,
        filters=request.filters,
    )
