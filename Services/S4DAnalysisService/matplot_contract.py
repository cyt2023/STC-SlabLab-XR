from __future__ import annotations

import csv
import json
from dataclasses import dataclass
from pathlib import Path

import numpy as np

from .models import FacetGridRequest
from .raw_reader import GridNumericResult


@dataclass(frozen=True)
class MatPlotAgentGridPackage:
    data_csv: Path
    contract_json: Path
    prompt_txt: Path


def build_matplotagent_cell_packages(
    output_directory: str | Path,
    request: FacetGridRequest,
    result: GridNumericResult,
) -> dict[str, MatPlotAgentGridPackage]:
    """Build one mandatory MatPlotAgent package per Facet Grid cell.

    Every package receives the grid-wide min/max, so independently generated
    panels still have identical encoding and remain visually comparable.
    """
    output = Path(output_directory)
    packages: dict[str, MatPlotAgentGridPackage] = {}
    cells = {cell.cell_id: cell for cell in result.cells}
    for depth_bucket in request.depthBuckets:
        for time_bucket in request.timeBuckets:
            cell_id = f"{time_bucket.id}__{depth_bucket.id}"
            if cell_id not in cells:
                continue
            cell = cells[cell_id]
            cell_request = request.model_copy(
                update={
                    "timeBuckets": [time_bucket],
                    "depthBuckets": [depth_bucket],
                }
            )
            cell_result = GridNumericResult(
                cells=(cell,),
                shared_minimum=result.shared_minimum,
                shared_maximum=result.shared_maximum,
                unit=result.unit,
            )
            packages[cell_id] = build_matplotagent_grid_package(
                output / "cells" / cell_id,
                cell_request,
                cell_result,
                cell_panel=True,
            )
    return packages


def build_matplotagent_grid_package(
    output_directory: str | Path,
    request: FacetGridRequest,
    result: GridNumericResult,
    *,
    cell_panel: bool = False,
) -> MatPlotAgentGridPackage:
    """Create one grid-level job package; never dispatch cells independently."""
    output = Path(output_directory)
    output.mkdir(parents=True, exist_ok=True)
    data_path = output / "grid_data.csv"
    contract_path = output / "grid_contract.json"
    prompt_path = output / "grid_prompt.txt"

    height, width = result.cells[0].values.shape
    with data_path.open("w", newline="", encoding="utf-8") as stream:
        writer = csv.writer(stream)
        writer.writerow(["cell_id", "x_index", "y_index", "value"])
        for cell in result.cells:
            for y_index in range(height):
                for x_index in range(width):
                    value = cell.values[y_index, x_index]
                    if np.isfinite(value):
                        writer.writerow(
                            [cell.cell_id, x_index, y_index, format(float(value), ".9g")]
                        )

    figure_width = 6 if cell_panel else 18
    figure_height = 4 if cell_panel else 9
    contract = {
        "contractVersion": "1.0",
        "datasetId": request.datasetId,
        "variableId": request.variableId,
        "chartType": request.chartType,
        "intent": {
            "rawText": request.rawIntent,
            "analyticTask": request.analyticTask,
        },
        "dimensionRoles": [
            assignment.model_dump() for assignment in request.dimensionRoles
        ],
        "grid": {
            "columns": [bucket.model_dump() for bucket in request.timeBuckets],
            "rows": [bucket.model_dump() for bucket in request.depthBuckets],
        },
        "spatialGrid": {
            "width": width,
            "height": height,
            "xMinimum": 0,
            "xMaximum": width - 1,
            "yMinimum": 0,
            "yMaximum": height - 1,
        },
        "layout": {
            "figureWidthInches": figure_width,
            "figureHeightInches": figure_height,
            "rightMargin": 0.98 if cell_panel else 0.88,
            "colorbarAxes": [0.91, 0.15, 0.015, 0.7],
            "showColorbar": not cell_panel,
        },
        "encoding": {
            "colorMap": request.colorMap,
            "scalePolicy": request.scalePolicy,
            "minimum": result.shared_minimum,
            "maximum": result.shared_maximum,
            "unit": result.unit,
            "missing": "transparent",
        },
        "requiredOutputs": {
            "image": "filename supplied by the outer MatPlotAgent generation prompt",
            "metadata": "chart_result.json",
            "layout": "one figure containing the complete facet grid",
        },
        "cellStatistics": [
            {
                "cellId": cell.cell_id,
                "validFraction": cell.valid_fraction,
                "framesUsed": list(cell.frames_used),
                "depthIndices": list(cell.depth_indices),
            }
            for cell in result.cells
        ],
    }
    contract_path.write_text(
        json.dumps(contract, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )

    colorbar_requirement = (
        "- Do not draw a per-cell colorbar. The Unity Grid owns one shared "
        "colorbar for all streamed cells."
        if cell_panel
        else (
            "- Draw one visible shared colorbar for the complete grid and label it\n"
            f"  {result.unit}. Do not create independent per-cell colorbars."
        )
    )
    layout_requirement = (
        "- Use a compact 6x4 inch figure and let the chart fill the panel. "
        "Do not reserve a colorbar margin."
        if cell_panel
        else (
            "- Use a wide 18x9 inch figure for the VR panel. Reserve the right "
            "margin with\n"
            "  `fig.subplots_adjust(right=0.88, wspace=0.25, hspace=0.40)`, "
            "create the\n"
            "  shared colorbar axes with "
            "`fig.add_axes([0.91, 0.15, 0.015, 0.7])`, and do\n"
            "  not call tight_layout/constrained_layout after adding that colorbar."
        )
    )
    prompt = f"""Create the complete S4D Facet Grid from grid_data.csv.

This is one grid-level MatPlotAgent job, not independent cell jobs.
Read grid_contract.json and obey it exactly.
The user's requested analytic task is `{request.analyticTask}`.
Their original instruction is:
{request.rawIntent or "Compare the distribution across all cells."}

Hard requirements:
- Render every requested cell in one figure using the declared row/column order.
- Use one shared colormap and the exact shared range
  [{result.shared_minimum}, {result.shared_maximum}] {result.unit}.
{colorbar_requirement}
{layout_requirement}
- Do not normalize, clip, aggregate, smooth, interpolate, or alter values.
- Missing coordinates stay transparent; do not replace them with zero.
- Use x_index and y_index as ordinal coordinates and label them as indices.
- The spatial grid is exactly width={width}, height={height}. Read these values
  from grid_contract.json `spatialGrid`; do not infer X/Y dimensions from time
  or depth bucket indices. Use the full ranges x=0..{width - 1} and
  y=0..{height - 1} for every cell.
- Use vectorized pandas/numpy reshaping such as pivot/pivot_table. Never use
  iterrows, list.index, or Python loops over individual pixels.
- After pivoting a cell, construct its complete array exactly by reindexing both
  axes and converting once, e.g.
  `pivoted.reindex(index=full_y, columns=full_x).to_numpy(dtype=float)`.
  Never scatter-assign a 2D pivot with `arr[y_indices, x_indices] = ...`;
  differently sized 1D index arrays do not form the required Cartesian grid.
- Use imshow with array coordinates. Show no more than 6 readable ticks per axis;
  never create one tick label for every x_index or y_index.
- Build tick positions as an integer NumPy array and index coordinate labels
  through `np.asarray(full_x)[x_ticks]` / `np.asarray(full_y)[y_ticks]`.
  A Python range or list cannot be indexed by a NumPy array.
- Save the image to the exact filename requested by the outer MatPlotAgent
  generation prompt. Do not hardcode final.png, initial.png, or a candidate name.
- Save chart_result.json containing the used cell order, colormap, minimum,
  maximum, unit, figureWidth={figure_width}, figureHeight={figure_height}, spatialWidth={width},
  spatialHeight={height}, and the requested output filename.
- Do not claim physical units, dates, significance, causality, or verification.
"""
    prompt_path.write_text(prompt, encoding="utf-8")
    return MatPlotAgentGridPackage(data_path, contract_path, prompt_path)
