# VolumeSTCube Unity API Integration

This repository is a Unity-side API integration layer built on top of the original **VolumeSTCube** project. It keeps the original rendering workflow and adds a reusable API so other Unity scripts or local tools can create spatio-temporal volume visualizations programmatically.

Original VolumeSTCube project: <https://github.com/Kapo-Huang/VolumeSTCube>

Paper: <https://ieeexplore.ieee.org/document/10858751>

## Input Data Requirements

This project is built for spatio-temporal volume data over China. The original preprocessing pipeline expects point samples with geographic coordinates and a measured variable:

```csv
lng,lat,val
116.40,39.90,82
121.47,31.23,64
```

Required fields:

- `lng` / `longitude` / `x`: longitude.
- `lat` / `latitude` / `y`: latitude.
- `val` / `value` / `z` / `variable`: the measured value, such as AQI, concentration, content, or temperature.
- Optional `t` / `time` / `time_index`: time. In the original Python workflow, time is usually represented by one CSV per timestamp, such as `LOC_AQI_0.csv`, `LOC_AQI_1.csv`, and so on.

The measured value is not treated as a spatial Z coordinate. The final volume uses:

```text
X axis = longitude direction
Y axis = latitude direction
Z axis = time direction
voxel value = processed variable/content value
```

The example data workflow starts from `locations.json` and `timeseriesdata.json`. `0_exampleDataMerge.py` joins station locations and time-series values into timestamped CSV files under `DataTransformationModule/exampleData/data_merged/`.

## Data Processing Workflow

The high-quality preprocessing path is:

```text
CSV point samples
-> EPSG:4326 longitude/latitude to EPSG:3857 projected coordinates
-> kriging interpolation over the China bounding box
-> expansion from 175 x 175 to 350 x 350
-> China boundary clipping with chinaChange.json
-> time-slice stacking into a 3D volume
-> 3D spatial/temporal smoothing
-> uint8 normalization
-> Unity .raw/.raw.ini export
-> Unity raw importer and volume renderer
```

Key scripts:

- `DataTransformationModule/exampleData/0_exampleDataMerge.py`: merges station metadata and time-series values into per-timestamp CSV files.
- `DataTransformationModule/1_KrigingInterpolation.py`: projects `lng/lat`, creates the China grid, runs kriging, clips outside-China cells, and writes interpolated JSON volumes.
- `DataTransformationModule/2_Smooth.py`: smooths the 3D volume, clips the China frame again, maps values to `uint8`, and exports `.raw/.ini` files for Unity.

Unity can also use the new quick CSV import path:

```text
Volume Rendering > Load dataset > Import CSV dataset
```

This reads a CSV with `x,y,z` or `lng,lat,val`, generates `.raw/.ini` inside Unity, and renders it immediately. This Unity-side path is useful for testing and API integration; the Python kriging path remains the preferred high-quality scientific preprocessing workflow.

## What This Project Adds

- A new Unity API layer under `RenderingModule/Assets/VolumeSTCubeAPI/`.
- A single public facade, `VolumeSTCubeAPI`, for creating and managing visualization views.
- JSON-based visualization creation through `VolumeSTCubeAPI.CreateViewFromJson(...)`.
- Direct point dataset rendering from:
  - JSON point arrays
  - C# `List<float>` / array inputs
  - local CSV files
- CSV-to-raw import through `VolumeSTCubeAPI.CreateViewFromCsvRaw(...)` and the Unity menu `Volume Rendering > Load dataset > Import CSV dataset`.
- Raw `.raw/.ini` loading through the original VolumeSTCube importer and renderer.
- A Unity Editor one-click smoke test under `Volume Rendering > Test > One-click API Smoke Test`.
- A small FastAPI example server that returns visualization JSON specs.

The original Unity renderer, scenes, shaders, materials, menu functions, and raw loading workflow are preserved.

## Unity Project Folder

Open this folder in Unity Hub:

```text
RenderingModule
```

Use Unity `2022.3 LTS` on Windows. If Unity asks to upgrade the project version, use an installed Unity `2022.3` version and let Unity refresh packages.

## Unified Interface

The wrapper API lives in:

```text
RenderingModule/Assets/VolumeSTCubeAPI/
```

The main entry point is:

```csharp
using UnityVolumeRendering;

VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromJson(json);
```

Other supported entry points use the same internal rendering path:

```csharp
VolumeSTCubeAPI.CreateView(data, config);
VolumeSTCubeAPI.CreateViewFromCsv(csvPath, config);
VolumeSTCubeAPI.CreateViewFromCsvRaw(csvPath, config);
VolumeSTCubeAPI.CreateViewFromPoints(xValues, yValues, tValues, variableValues, config);
VolumeSTCubeAPI.ApplyTimeFilter(viewId, 0.0f, 1.0f);
VolumeSTCubeAPI.SetVisible(viewId, true);
VolumeSTCubeAPI.DestroyView(viewId);
```

For `.raw` input, the API reuses the original importer and renderer:

```text
DatasetIniReader -> RawDatasetImporter -> VolumeObjectFactory -> VolumeRenderedObject
```

That means external Unity scripts can call one API instead of manually touching the original VolumeSTCube internals.

## Main Local API Usage

### 1. Render Existing `.raw/.ini` Data

Use this when testing generated VolumeSTCube data. The `.raw` file is the main data file. The `.raw.ini` file is its matching metadata file.

```json
{
  "viewType": "VolumeSTCube",
  "viewId": "raw_volume_view",
  "datasetName": "raw_dataset",
  "dataMode": "rawFiles",
  "rawFiles": ["C:/path/to/volume_salt_data_time_0_255.raw"],
  "iniFiles": ["C:/path/to/volume_salt_data_time_0_255.raw.ini"],
  "render": {
    "mode": "Volume",
    "opacity": 1.0
  }
}
```

When using the original Unity menu `Volume Rendering > Load dataset > Load raw dataset`, select the `.raw` file, not the `.raw.ini` file. The `.raw.ini` file must stay next to it and have the matching name.

### 2. Render From CSV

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

### 3. Render From JSON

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

### 4. Render From Point Lists

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromPoints(
    xValues,
    yValues,
    tValues,
    variableValues,
    VolumeSTCubeConfig.Default("point_dataset_view")
);
```

### 5. Import CSV And Generate Raw In Unity

Use this when the input CSV contains point samples and Unity should generate `.raw/.ini` before rendering.

Default CSV headers:

```csv
x,y,z
116.40,39.90,82
121.47,31.23,64
```

Supported aliases include `lng/lat/val` and `longitude/latitude/value`.

Unity menu:

```text
Volume Rendering > Load dataset > Import CSV dataset
```

Unity C#:

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromCsvRaw(
    "C:/path/to/data.csv",
    VolumeSTCubeConfig.Default("csv_raw_view")
);
```

JSON API:

```json
{
  "viewType": "VolumeSTCube",
  "viewId": "csv_raw_view",
  "datasetName": "csv_raw_dataset",
  "dataMode": "csvRaw",
  "csvFile": "C:/path/to/data.csv",
  "csvColumns": {
    "x": "longitude",
    "y": "latitude",
    "variable": "value"
  }
}
```

## Unity Smoke Test

Fast path:

1. Open `RenderingModule` as the Unity project.
2. Use `Volume Rendering > Test > One-click API Smoke Test`.
3. Confirm a `VolumeSTCubeView_one_click_point_test` object and `VolumeRenderedObject` appear in the scene.
4. Use `Volume Rendering > Test > Clear One-click Smoke Test` to remove the generated smoke-test objects.

This one-click test uses built-in inline point data in `RenderingModule/Assets/Editor/VolumeSTCubeOneClickTest.cs`. It does not require external `.raw` files, so it is the fastest way to prove the unified JSON API works.

Raw-data test:

1. Open `RenderingModule` as the Unity project.
2. Use `Volume Rendering > Load dataset > Load raw dataset`.
3. Select a generated `.raw` file, for example `volume_salt_data_time_0_255.raw`.
4. Keep the matching `.raw.ini` file in the same folder, for example `volume_salt_data_time_0_255.raw.ini`.
5. Confirm a `VolumeRenderedObject` appears and the volume is visible in Scene view.

Manual path:

1. Create an empty GameObject.
2. Add `VolumeSTCubeJsonRunner`.
3. Paste a JSON spec into `jsonSpec`, or provide CSV/raw file paths.
4. Use the component context menu:
   - `Render JSON Spec`
   - or `Build JSON From Paths And Render`
5. Confirm a `VolumeSTCubeView_<viewId>` object and `VolumeRenderedObject` appear in the scene.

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
3. Select the generated `.raw` file. The matching `.raw.ini` file is read as metadata.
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
- `docs/PROJECT_LOG.md`
