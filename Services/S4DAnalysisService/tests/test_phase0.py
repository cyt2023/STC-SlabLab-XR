from __future__ import annotations

import json
import shutil
import unittest
import uuid
from pathlib import Path

import numpy as np

from Services.MatPlotAgent.local_run import preflight_code_warnings
from Services.S4DAnalysisService.matplot_contract import (
    build_matplotagent_cell_packages,
    build_matplotagent_grid_package,
)
from Services.S4DAnalysisService.digest import build_deterministic_digest
from Services.S4DAnalysisService.models import FacetGridRequest, VolumeManifest
from Services.S4DAnalysisService.app import resolve_intent_text
from Services.S4DAnalysisService.models import IntentResolutionRequest
from Services.S4DAnalysisService.raw_reader import (
    RawVolumeReader,
    validate_manifest_files,
)
from Services.S4DAnalysisService.preview_renderer import render_preview_atlas
from Services.S4DAnalysisService.snapshot_store import SnapshotStore


class PhaseZeroTests(unittest.TestCase):
    def setUp(self) -> None:
        runtime_test_root = (
            Path(__file__).resolve().parents[3] / ".runtime" / "s4d-analysis-tests"
        )
        runtime_test_root.mkdir(parents=True, exist_ok=True)
        self.root = runtime_test_root / uuid.uuid4().hex
        self.root.mkdir()
        frames = []
        arrays = [
            np.array(
                [
                    [[0, 10], [20, 30]],
                    [[0, 30], [40, 50]],
                ],
                dtype=np.uint8,
            ),
            np.array(
                [
                    [[0, 20], [30, 40]],
                    [[0, 40], [50, 60]],
                ],
                dtype=np.uint8,
            ),
        ]
        for index, array in enumerate(arrays):
            path = self.root / f"v_t{index}.raw"
            array.tofile(path)
            frames.append(
                {
                    "frameId": f"v_t{index}",
                    "timeIndex": index,
                    "temporalMeaning": "instantaneous",
                    "path": path.name,
                    "expectedBytes": 8,
                    "sha256": None,
                }
            )
        self.manifest_path = self.root / "manifest.json"
        self.manifest_path.write_text(
            json.dumps(
                {
                    "schemaVersion": "1.0",
                    "datasetId": "synthetic",
                    "datasetVersion": "1",
                    "dimensions": {"x": 2, "y": 2, "z": 2},
                    "storageOrder": "ZYX",
                    "defaultVoxelType": "uint8",
                    "coordinates": {
                        "x": {"kind": "ordinal_index", "unit": "x_index"},
                        "y": {"kind": "ordinal_index", "unit": "y_index"},
                        "depth": {
                            "kind": "ordinal_index",
                            "unit": "depth_index",
                            "positive": "down",
                            "excludedIndices": [],
                        },
                    },
                    "variables": {
                        "v": {
                            "displayName": "V",
                            "unit": "encoded_intensity",
                            "valueSemantics": "encoded_intensity",
                            "voxelType": "uint8",
                            "scale": 1.0,
                            "offset": 0.0,
                            "missingRawValues": [0],
                            "frames": frames,
                        }
                    },
                    "assumptions": [],
                }
            ),
            encoding="utf-8",
        )

    def tearDown(self) -> None:
        shutil.rmtree(self.root, ignore_errors=True)

    def request(self) -> FacetGridRequest:
        return FacetGridRequest.model_validate(
            {
                "datasetId": "synthetic",
                "variableId": "v",
                "timeBuckets": [
                    {"id": "both", "label": "Both", "indices": [0, 1]}
                ],
                "depthBuckets": [
                    {"id": "all", "label": "All", "indices": [0, 1]}
                ],
            }
        )

    def test_manifest_and_exact_file_sizes_validate(self) -> None:
        manifest = VolumeManifest.load(self.manifest_path)
        self.assertEqual("synthetic", manifest.datasetId)
        report = validate_manifest_files(self.manifest_path)
        self.assertTrue(report.valid, report.errors)
        self.assertEqual(2, report.checkedFiles)

        with (self.root / "v_t1.raw").open("ab") as stream:
            stream.write(b"\0")
        report = validate_manifest_files(self.manifest_path)
        self.assertFalse(report.valid)
        self.assertIn("expected 8 bytes, found 9", report.errors[0])

    def test_at_scale_request_accepts_nine_by_nine_drill_grid(self) -> None:
        time_buckets = [
            {"id": f"time_{index}", "label": f"Time {index}", "indices": [0]}
            for index in range(9)
        ]
        depth_buckets = [
            {"id": f"depth_{index}", "label": f"Depth {index}", "indices": [0]}
            for index in range(9)
        ]
        request = FacetGridRequest.model_validate(
            {
                "datasetId": "synthetic",
                "variableId": "v",
                "timeBuckets": time_buckets,
                "depthBuckets": depth_buckets,
                "requestedCellIds": [
                    f"time_{time}__depth_{depth}"
                    for depth in range(9)
                    for time in range(9)
                ],
            }
        )
        self.assertEqual(9, len(request.timeBuckets))
        self.assertEqual(9, len(request.depthBuckets))
        self.assertEqual(81, len(request.requestedCellIds))

    def test_grid_aggregation_excludes_missing_and_shares_scale(self) -> None:
        result = RawVolumeReader(self.manifest_path).materialize_grid(self.request())
        self.assertEqual(1, len(result.cells))
        np.testing.assert_allclose(
            result.cells[0].values,
            np.array([[np.nan, 25], [35, 45]], dtype=np.float32),
            equal_nan=True,
        )
        self.assertAlmostEqual(0.75, result.cells[0].valid_fraction)
        self.assertEqual(25, result.shared_minimum)
        self.assertEqual(45, result.shared_maximum)

    def test_digest_compares_immutable_cell_statistics(self) -> None:
        result = RawVolumeReader(self.manifest_path).materialize_grid(self.request())
        metadata = SnapshotStore(self.root / "digest-snapshots").create(
            "digest-snapshot",
            self.manifest_path,
            self.request(),
            result,
            "s4d-job",
            "matplot-job",
        )
        digest = build_deterministic_digest(metadata)
        self.assertEqual("DISTRIBUTION DIGEST", digest["headline"])
        self.assertEqual("both__all", digest["highestCell"])
        self.assertIn("highest mean", digest["summary"])
        self.assertEqual(4, len(digest["findings"]))

    def test_preview_atlas_uses_materialized_grid(self) -> None:
        result = RawVolumeReader(self.manifest_path).materialize_grid(self.request())
        png = render_preview_atlas(result, column_count=1, row_count=1)
        self.assertTrue(png.startswith(b"\x89PNG\r\n\x1a\n"))
        self.assertIn(b"IHDR", png)
        self.assertTrue(png.endswith(b"IEND\xaeB`\x82"))

    def test_ground_volume_preserves_depth_and_aggregates_time(self) -> None:
        reader = RawVolumeReader(self.manifest_path)
        volume = reader.materialize_aggregate_volume(
            self.request(), "both__all"
        )
        self.assertEqual((2, 2, 2), volume.values.shape)
        np.testing.assert_allclose(
            volume.values,
            np.array(
                [
                    [[np.nan, 15], [25, 35]],
                    [[np.nan, 35], [45, 55]],
                ],
                dtype=np.float32,
            ),
            equal_nan=True,
        )
        self.assertEqual((0, 1), volume.frames_used)
        self.assertEqual((0, 1), volume.depth_indices)

    def test_snapshot_is_durable_and_ground_uses_its_request(self) -> None:
        request = self.request()
        result = RawVolumeReader(self.manifest_path).materialize_grid(request)
        store = SnapshotStore(self.root / "snapshots")
        metadata = store.create(
            "snapshot-1",
            self.manifest_path,
            request,
            result,
            "local-job",
            "remote-job",
        )
        self.assertEqual("pending", metadata["status"])
        self.assertEqual("synthetic", metadata["datasetId"])
        self.assertEqual(1, len(metadata["cells"]))
        store.set_status("snapshot-1", "completed")
        volume, cell = store.aggregate_volume("snapshot-1", "both__all")
        self.assertEqual((2, 2, 2), volume.shape)
        self.assertEqual([0, 1], cell["framesUsed"])
        self.assertTrue(
            (self.root / "snapshots" / "snapshot-1" / "ground" /
             "both__all.npy").is_file()
        )

    def test_matplotagent_package_is_grid_level_and_fixed_scale(self) -> None:
        request = FacetGridRequest.model_validate(
            {
                **self.request().model_dump(),
                "rawIntent": "Find unusual hot spots.",
                "analyticTask": "find_anomalies",
                "dimensionRoles": [
                    {"dimension": "time", "role": "faceted"},
                    {"dimension": "depth", "role": "faceted"},
                    {"dimension": "horizontal", "role": "mapped"},
                    {"dimension": "variable", "role": "fixed"},
                ],
            }
        )
        result = RawVolumeReader(self.manifest_path).materialize_grid(request)
        package = build_matplotagent_grid_package(
            self.root / "job", request, result
        )
        contract = json.loads(package.contract_json.read_text(encoding="utf-8"))
        self.assertEqual("shared_across_grid", contract["encoding"]["scalePolicy"])
        self.assertEqual(25, contract["encoding"]["minimum"])
        self.assertEqual({"width": 2, "height": 2, "xMinimum": 0,
                          "xMaximum": 1, "yMinimum": 0, "yMaximum": 1},
                         contract["spatialGrid"])
        self.assertEqual(18, contract["layout"]["figureWidthInches"])
        self.assertEqual(9, contract["layout"]["figureHeightInches"])
        self.assertEqual("find_anomalies", contract["intent"]["analyticTask"])
        self.assertEqual("mapped", contract["dimensionRoles"][2]["role"])
        prompt = package.prompt_txt.read_text()
        self.assertIn("Find unusual hot spots.", prompt)
        self.assertIn("one grid-level MatPlotAgent job", prompt)
        self.assertIn("Never use\n  iterrows", prompt)
        self.assertIn("pivoted.reindex(index=full_y", prompt)
        self.assertIn("np.asarray(full_x)[x_ticks]", prompt)
        self.assertIn("width=2, height=2", prompt)
        self.assertIn("spatialWidth=2", prompt)
        self.assertIn("wide 18x9 inch figure", prompt)
        self.assertIn("fig.add_axes([0.91, 0.15, 0.015, 0.7])", prompt)
        self.assertIn("one visible shared colorbar", prompt)
        self.assertTrue(package.data_csv.is_file())

    def test_cell_packages_keep_one_shared_scale(self) -> None:
        request = FacetGridRequest.model_validate(
            {
                "datasetId": "synthetic",
                "variableId": "v",
                "timeBuckets": [
                    {"id": "t0", "label": "T0", "indices": [0]},
                    {"id": "t1", "label": "T1", "indices": [1]},
                ],
                "depthBuckets": [
                    {"id": "z0", "label": "Z0", "indices": [0]},
                    {"id": "z1", "label": "Z1", "indices": [1]},
                ],
            }
        )
        result = RawVolumeReader(self.manifest_path).materialize_grid(request)
        packages = build_matplotagent_cell_packages(
            self.root / "cell-job", request, result
        )
        self.assertEqual(
            {"t0__z0", "t1__z0", "t0__z1", "t1__z1"}, set(packages)
        )
        for package in packages.values():
            contract = json.loads(
                package.contract_json.read_text(encoding="utf-8")
            )
            self.assertEqual(1, len(contract["grid"]["columns"]))
            self.assertEqual(1, len(contract["grid"]["rows"]))
            self.assertFalse(contract["layout"]["showColorbar"])
            self.assertEqual(6, contract["layout"]["figureWidthInches"])
            self.assertEqual(result.shared_minimum, contract["encoding"]["minimum"])
            self.assertEqual(result.shared_maximum, contract["encoding"]["maximum"])
            self.assertIn(
                "Do not draw a per-cell colorbar",
                package.prompt_txt.read_text(encoding="utf-8"),
            )

    def test_partial_grid_keeps_requested_shared_scale(self) -> None:
        request = FacetGridRequest.model_validate(
            {
                "datasetId": "synthetic",
                "variableId": "v",
                "timeBuckets": [
                    {"id": "t0", "label": "T0", "indices": [0]},
                    {"id": "t1", "label": "T1", "indices": [1]},
                ],
                "depthBuckets": [
                    {"id": "z0", "label": "Z0", "indices": [0]},
                    {"id": "z1", "label": "Z1", "indices": [1]},
                ],
                "requestedCellIds": ["t1__z0"],
                "hasSharedScaleOverride": True,
                "sharedScaleMinimum": -10.0,
                "sharedScaleMaximum": 100.0,
            }
        )
        result = RawVolumeReader(self.manifest_path).materialize_grid(request)
        self.assertEqual(["t1__z0"], [cell.cell_id for cell in result.cells])
        self.assertEqual(-10.0, result.shared_minimum)
        self.assertEqual(100.0, result.shared_maximum)
        packages = build_matplotagent_cell_packages(
            self.root / "partial-job", request, result
        )
        self.assertEqual(["t1__z0"], list(packages))

    def test_matplotagent_preflight_rejects_pixel_loops(self) -> None:
        unsafe = """
for y_idx in pivoted.index:
    for x_idx in pivoted.columns:
        grid[y_idx, x_idx] = pivoted.loc[y_idx, x_idx]
"""
        self.assertTrue(preflight_code_warnings(unsafe, "initial.png"))
        self.assertTrue(
            preflight_code_warnings(
                "for y_idx in y_indices:\n    for x_idx in x_indices:\n        pass",
                "initial.png",
            )
        )
        self.assertTrue(
            preflight_code_warnings(
                "arr[y_indices, x_indices] = pivoted.values",
                "initial.png",
            )
        )
        self.assertTrue(
            preflight_code_warnings(
                "labels = full_x_indices[x_ticks]",
                "initial.png",
            )
        )
        safe = """
grid = pivoted.reindex(index=y_indices, columns=x_indices).to_numpy()
fig.savefig('initial.png')
"""
        self.assertFalse(preflight_code_warnings(safe, "initial.png"))

    def test_intent_resolution_is_structured_and_marks_fallback(self) -> None:
        anomaly = resolve_intent_text(
            IntentResolutionRequest(
                text="找出每个区域里的异常热点",
                variableId="v",
                variableDisplayName="V",
                unit="encoded_intensity",
            )
        )
        self.assertEqual("find_anomalies", anomaly.analyticTask)
        self.assertFalse(anomaly.usedFallback)
        self.assertIn("V", anomaly.focus)

        fallback = resolve_intent_text(
            IntentResolutionRequest(text="请帮我看看这些九宫格")
        )
        self.assertEqual(
            "characterize_distribution", fallback.analyticTask
        )
        self.assertTrue(fallback.usedFallback)

        empty = resolve_intent_text(IntentResolutionRequest())
        self.assertEqual("characterize_distribution", empty.analyticTask)
        self.assertTrue(empty.usedFallback)


if __name__ == "__main__":
    unittest.main()
