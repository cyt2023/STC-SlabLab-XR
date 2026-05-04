# VolumeSTCube API Usage

## What this API does

The Unity API creates and manages VolumeSTCube views from C# or JSON. It wraps the original `.raw` loading and rendering path:

`DatasetIniReader` -> `RawDatasetImporter` -> `VolumeObjectFactory` -> `VolumeRenderedObject`

It can also take direct `x, y, t, variable` point data, generate a runtime `VolumeDataset` in Unity, and render it through the same original `VolumeObjectFactory`.

The public facade is `VolumeSTCubeAPI`. Other Unity scripts should call this facade instead of directly calling the original importer, factory, or renderer classes.

## What it does not do

It does not move rendering to the server or replace the Unity renderer. The direct point-data path uses simple Unity-side grid splatting, not the full Python kriging/smoothing pipeline.

## Create a view from C#

```csharp
using UnityVolumeRendering;

var data = new VolumeSTCubeData
{
    datasetName = "air_pollution_example",
    rawFilePaths = new List<string> { "C:/path/to/volume_salt_data_time_0_255.raw" },
    iniFilePaths = new List<string> { "C:/path/to/volume_salt_data_time_0_255.raw.ini" }
};

var config = VolumeSTCubeConfig.Default("example_view");
config.position = Vector3.zero;
config.scale = Vector3.one;
config.renderMode = VolumeSTCubeRenderMode.Volume;

VolumeSTCubeView view = VolumeSTCubeAPI.CreateView(data, config);
```

For a point-data collection, Unity code can call:

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromPoints(
    xValues,
    yValues,
    tValues,
    variableValues,
    VolumeSTCubeConfig.Default("point_dataset_view")
);
```

The four lists should describe the same point collection, so `xValues[i]`, `yValues[i]`, `tValues[i]`, and `variableValues[i]` belong to the same sample.

For a CSV file in the workspace, Unity code can call:

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromCsv(
    "C:/path/to/points.csv",
    VolumeSTCubeConfig.Default("csv_point_dataset_view")
);
```

By default, the CSV loader looks for headers named `x`, `y`, `t`, and `variable`. You can also specify any column names:

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromCsv(
    "C:/path/to/points.csv",
    "longitude",
    "latitude",
    "time_index",
    "temperature",
    VolumeSTCubeConfig.Default("csv_point_dataset_view")
);
```

To import a CSV, generate `.raw/.ini`, and render the generated raw volume in one call:

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromCsvRaw(
    "C:/path/to/points.csv",
    VolumeSTCubeConfig.Default("csv_raw_view")
);
```

`CreateViewFromCsvRaw` accepts `x,y,z` by default, and also recognizes common aliases such as `lng,lat,val` and `longitude,latitude,value`. If the CSV has a time column, pass it explicitly:

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromCsvRaw(
    "C:/path/to/points.csv",
    "longitude",
    "latitude",
    "time_index",
    "temperature",
    VolumeSTCubeConfig.Default("csv_raw_view")
);
```

## Create a view from JSON

```csharp
string json = "...";
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromJson(json);
```

For an in-scene smoke test, add `VolumeSTCubeJsonRunner` to an empty GameObject, paste the JSON into `jsonSpec`, then run the component context menu `Render JSON Spec`.

For a one-click Editor smoke test, use:

```text
Volume Rendering > Test > One-click API Smoke Test
```

This creates a `VolumeSTCubeJsonRunner`, fills a known-good inline point-data JSON spec, and calls `VolumeSTCubeAPI.CreateViewFromJson(...)`.

Supported raw-file JSON:

```json
{
  "viewType": "VolumeSTCube",
  "viewId": "example_view",
  "datasetName": "air_pollution_example",
  "dataMode": "rawFiles",
  "rawFiles": ["C:/path/to/volume_salt_data_time_0_255.raw"],
  "iniFiles": ["C:/path/to/volume_salt_data_time_0_255.raw.ini"],
  "render": {
    "mode": "Volume",
    "showBoundingBox": true,
    "showTimeAxis": true,
    "enableInteraction": true,
    "opacity": 1.0
  },
  "transform": {
    "position": [0, 0, 0],
    "rotation": [0, 0, 0],
    "scale": [1, 1, 1]
  },
  "filters": {
    "timeMin": 0.0,
    "timeMax": 1.0,
    "variableMin": 0.0,
    "variableMax": 1.0
  }
}
```

When testing through the original Unity menu, select the `.raw` file. The matching `.raw.ini` file is metadata and must stay next to the `.raw` file.

Supported direct point-data JSON:

```json
{
  "viewType": "VolumeSTCube",
  "viewId": "point_volume_view",
  "datasetName": "point_data_example",
  "dataMode": "pointData",
  "points": [
    {"x": 1.0, "y": 2.0, "t": 0.1, "variable": 20.5},
    {"x": 1.5, "y": 2.2, "t": 0.2, "variable": 25.0}
  ],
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

Use `"mode": "PointPreview"` only when you want a simple point cloud preview instead of volume rendering.

Supported CSV JSON:

```json
{
  "viewType": "VolumeSTCube",
  "viewId": "csv_volume_view",
  "datasetName": "csv_point_data",
  "dataMode": "pointData",
  "csvFile": "C:/path/to/points.csv",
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

Supported CSV-to-raw JSON:

```json
{
  "viewType": "VolumeSTCube",
  "viewId": "csv_raw_view",
  "datasetName": "csv_raw_data",
  "dataMode": "csvRaw",
  "csvFile": "C:/path/to/points.csv",
  "csvColumns": {
    "x": "longitude",
    "y": "latitude",
    "t": "time_index",
    "variable": "temperature"
  },
  "pointGrid": {
    "dimX": 128,
    "dimY": 128,
    "dimT": 32,
    "splatRadius": 2
  }
}
```

## Connect to FastAPI

Add `VolumeSTCubeServerClient` to a Unity GameObject, then call:

```csharp
GetComponent<VolumeSTCubeServerClient>().LoadExampleFromServer();
```

The component GETs a JSON spec and passes it to `VolumeSTCubeAPI.CreateViewFromJson`.

## Current limitations

- Unity handles rendering.
- The server only prepares data/specs.
- Direct point-data rendering is available, but it uses simple grid splatting.
- For production-quality interpolation, Python preprocessing can still generate `.raw` and `.ini`.
- Time filtering and opacity only call existing scene/controller hooks when compatible objects are present.
