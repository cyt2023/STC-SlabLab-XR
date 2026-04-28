# VolumeSTCube Unity API Integration

This repository is a Unity-side API integration layer built on top of the original **VolumeSTCube** project. It keeps the original rendering workflow and adds a reusable API so other Unity scripts or local tools can create spatio-temporal volume visualizations programmatically.

Original VolumeSTCube project: <https://github.com/Kapo-Huang/VolumeSTCube>

Paper: <https://ieeexplore.ieee.org/document/10858751>

## What This Project Adds

- A new Unity API layer under `RenderingModule/Assets/VolumeSTCubeAPI/`.
- JSON-based visualization creation through `VolumeSTCubeAPI.CreateViewFromJson(...)`.
- Direct point dataset rendering from:
  - JSON point arrays
  - C# `List<float>` / array inputs
  - local CSV files
- Raw `.raw/.ini` loading through the original VolumeSTCube importer and renderer.
- A small FastAPI example server that returns visualization JSON specs.

The original Unity renderer, scenes, shaders, materials, menu functions, and raw loading workflow are preserved.

## Main Local API Usage

### 1. Render From CSV

CSV example:

```csv
longitude,latitude,time_index,temperature
1.0,2.0,0.1,20.5
1.5,2.2,0.2,25.0
```

Unity C#:

```csharp
using UnityVolumeRendering;

VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromCsv(
    "C:/path/to/data.csv",
    "longitude",
    "latitude",
    "time_index",
    "temperature",
    VolumeSTCubeConfig.Default("csv_point_dataset_view")
);
```

### 2. Render From JSON

```json
{
  "viewType": "VolumeSTCube",
  "viewId": "csv_volume_view",
  "datasetName": "csv_point_data",
  "dataMode": "pointData",
  "csvFile": "C:/path/to/data.csv",
  "csvColumns": {
    "x": "longitude",
    "y": "latitude",
    "t": "time_index",
    "variable": "temperature"
  },
  "render": {
    "mode": "Volume",
    "opacity": 1.0
  },
  "pointGrid": {
    "dimX": 64,
    "dimY": 64,
    "dimT": 32,
    "splatRadius": 2
  }
}
```

Unity C#:

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromJson(json);
```

### 3. Render From Point Lists

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromPoints(
    xValues,
    yValues,
    tValues,
    variableValues,
    VolumeSTCubeConfig.Default("point_dataset_view")
);
```

### 4. Render Existing `.raw/.ini` Data

```json
{
  "viewType": "VolumeSTCube",
  "viewId": "raw_volume_view",
  "datasetName": "raw_dataset",
  "dataMode": "rawFiles",
  "rawFiles": ["C:/path/to/file.raw"],
  "iniFiles": ["C:/path/to/file.raw.ini"],
  "render": {
    "mode": "Volume",
    "opacity": 1.0
  }
}
```

## Unity Smoke Test

1. Open `RenderingModule` as the Unity project.
2. Create an empty GameObject.
3. Add `VolumeSTCubeJsonRunner`.
4. Paste a JSON spec into `jsonSpec`, or provide CSV/raw file paths.
5. Use the component context menu:
   - `Render JSON Spec`
   - or `Build JSON From Paths And Render`
6. Confirm a `VolumeSTCubeView_<viewId>` object and `VolumeRenderedObject` appear in the scene.

## FastAPI Example

The example server only returns JSON specs. Rendering still happens in Unity.

```bash
cd server_example
pip install -r requirements.txt
uvicorn main:app --reload --host 0.0.0.0 --port 8000
```

Unity can request the server through `VolumeSTCubeServerClient`.

## Original Manual Workflow

The original VolumeSTCube workflow is still available:

1. Open `RenderingModule` in Unity.
2. Use `Volume Rendering > Load dataset > Load raw dataset`.
3. Load generated `.raw/.ini` files.
4. Render and interact with the original VolumeSTCube scene.

## Current Limitations

- Unity rendering is preserved and still happens locally.
- CSV/point-data input is converted to a runtime `VolumeDataset` using simple grid binning/splatting.
- For high-quality scientific interpolation, the original Python preprocessing pipeline and kriging workflow may still be preferable.
- Server integration currently sends visualization specs; it does not render images or videos.

## Documentation

- `docs/PROJECT_STRUCTURE_SUMMARY.md`
- `docs/API_USAGE.md`
- `docs/API_LIMITATIONS.md`
- `docs/TEST_PLAN.md`
