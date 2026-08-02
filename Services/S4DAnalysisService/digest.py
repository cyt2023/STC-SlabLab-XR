from __future__ import annotations

from typing import Any


def build_deterministic_digest(snapshot: dict[str, Any]) -> dict[str, Any]:
    """Build an evidence-only Grid digest from immutable snapshot metadata."""
    request = snapshot.get("request") or {}
    cells = [cell for cell in snapshot.get("cells", []) if "mean" in cell]
    task = request.get("analyticTask", "characterize_distribution")
    raw_intent = request.get("rawIntent", "")
    if not cells:
        return {
            "headline": "GRID DIGEST",
            "summary": "No completed cell statistics are available yet.",
            "findings": [],
            "highestCell": "",
            "lowestCell": "",
            "widestCell": "",
            "analyticTask": task,
            "rawIntent": raw_intent,
            "generatedBy": "deterministic",
        }

    highest = max(cells, key=lambda cell: float(cell["mean"]))
    lowest = min(cells, key=lambda cell: float(cell["mean"]))
    widest = max(
        cells,
        key=lambda cell: float(cell["maximum"]) - float(cell["minimum"]),
    )
    validest = max(cells, key=lambda cell: float(cell.get("validFraction", 0.0)))
    summary = (
        f"{highest['cellId']} has the highest mean ({highest['mean']:.4g}); "
        f"{lowest['cellId']} has the lowest ({lowest['mean']:.4g}). "
        f"{widest['cellId']} spans the widest range "
        f"({widest['minimum']:.4g} to {widest['maximum']:.4g})."
    )
    findings = [
        f"Highest mean: {highest['cellId']} ({highest['mean']:.4g}).",
        f"Lowest mean: {lowest['cellId']} ({lowest['mean']:.4g}).",
        (
            f"Widest range: {widest['cellId']} "
            f"({float(widest['maximum']) - float(widest['minimum']):.4g})."
        ),
        (
            f"Best valid coverage: {validest['cellId']} "
            f"({float(validest.get('validFraction', 0.0)) * 100:.1f}%)."
        ),
    ]
    return {
        "headline": _headline_for_task(task),
        "summary": summary,
        "findings": findings,
        "highestCell": highest["cellId"],
        "lowestCell": lowest["cellId"],
        "widestCell": widest["cellId"],
        "analyticTask": task,
        "rawIntent": raw_intent,
        "generatedBy": "deterministic",
    }


def _headline_for_task(task: str) -> str:
    return {
        "find_anomalies": "ANOMALY DIGEST",
        "determine_range": "RANGE DIGEST",
        "characterize_trend": "TREND DIGEST",
        "correlate": "RELATIONSHIP DIGEST",
        "cluster": "PATTERN GROUP DIGEST",
    }.get(task, "DISTRIBUTION DIGEST")
