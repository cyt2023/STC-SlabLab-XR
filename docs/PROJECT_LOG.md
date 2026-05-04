# Project Log

## 2026-05-04 Unity API integration status

The project now provides a Unity-side wrapper around the original VolumeSTCube rendering workflow. The original editor menu, importer, renderer, shaders, scenes, and resources are kept intact. The new code is added under `RenderingModule/Assets/VolumeSTCubeAPI/` and exposes a stable facade named `VolumeSTCubeAPI`.

## Unified interface

External Unity code can create visualizations through these calls:

```csharp
VolumeSTCubeAPI.CreateView(data, config);
VolumeSTCubeAPI.CreateViewFromJson(json);
VolumeSTCubeAPI.CreateViewFromCsv(csvPath, config);
VolumeSTCubeAPI.CreateViewFromCsvRaw(csvPath, config);
VolumeSTCubeAPI.CreateViewFromGeoCsv(csvPath, config);
VolumeSTCubeAPI.CreateViewFromPoints(xValues, yValues, tValues, variableValues, config);
```

Created views can be managed through:

```csharp
VolumeSTCubeAPI.ApplyTimeFilter(viewId, tMin, tMax);
VolumeSTCubeAPI.SetVisible(viewId, visible);
VolumeSTCubeAPI.DestroyView(viewId);
VolumeSTCubeAPI.ClearAll();
```

For `.raw` data, the wrapper calls the original VolumeSTCube path:

```text
DatasetIniReader -> RawDatasetImporter -> VolumeObjectFactory -> VolumeRenderedObject
```

This means the project supports a unified API without replacing the proven renderer.

## Test entry points

One-click API smoke test:

```text
Volume Rendering > Test > One-click API Smoke Test
```

This test creates a `VolumeSTCubeJsonRunner`, injects an inline point-data JSON spec, and calls `VolumeSTCubeAPI.CreateViewFromJson(...)`. It should create `VolumeSTCubeView_one_click_point_test` and at least one `VolumeRenderedObject`.

Cleanup:

```text
Volume Rendering > Test > Clear One-click Smoke Test
```

Manual raw data test:

```text
Volume Rendering > Load dataset > Load raw dataset
```

Select the `.raw` file, for example:

```text
volume_salt_data_time_0_255.raw
```

Keep the matching metadata file in the same folder:

```text
volume_salt_data_time_0_255.raw.ini
```

The `.raw.ini` file is not the primary file selected in the file picker. It provides dimensions, format, skip bytes, and related import settings for the `.raw` file.

CSV-to-raw import test:

```text
Volume Rendering > Load dataset > Import CSV dataset
```

This entry accepts CSV files with `x,y,z` or geographic aliases such as `lng,lat,val` and `longitude,latitude,value`. Unity generates `.raw/.raw.ini` in `Application.persistentDataPath/VolumeSTCubeGeneratedRaw/`, then immediately renders the generated raw dataset through the same original raw importer path.

External API calls can use:

```csharp
VolumeSTCubeAPI.CreateViewFromCsvRaw(csvPath, config);
VolumeSTCubeAPI.CreateViewFromGeoCsv(csvPath, config);
```

JSON specs can use:

```json
{
  "dataMode": "csvRaw",
  "csvFile": "C:/path/to/data.csv"
}
```

## Test data used

The one-click API smoke test uses inline point samples in:

```text
RenderingModule/Assets/Editor/VolumeSTCubeOneClickTest.cs
```

The raw-data workflow was prepared for generated VolumeSTCube files named like:

```text
volume_salt_data_time_0_255.raw
volume_salt_data_time_0_255.raw.ini
volume_salt_data_time_1_255.raw
volume_salt_data_time_1_255.raw.ini
```

These files are data artifacts and are not required for the one-click API smoke test.

## Acceptance result

The codebase now satisfies the core encapsulation requirement: other Unity scripts can create VolumeSTCube visualizations through a single public API facade instead of manually wiring importer and renderer internals.

Expected acceptance checks:

- `RenderingModule` opens as the Unity project.
- `Volume Rendering > Test > One-click API Smoke Test` creates a visible test volume.
- `Volume Rendering > Load dataset > Import CSV dataset` accepts a CSV and creates a rendered raw-backed volume.
- Calling `VolumeSTCubeAPI.CreateViewFromJson(...)` with either point data or raw-file paths creates a `VolumeSTCubeView`.
- Calling `VolumeSTCubeAPI.CreateViewFromCsvRaw(...)` generates `.raw/.ini` and renders the generated raw dataset.
- The generated hierarchy contains `VolumeRenderedObject`, proving that the wrapper reaches the original renderer.
- Raw files can still be loaded through the original manual menu, preserving backward compatibility.

## Current boundaries

- Rendering remains inside Unity.
- `server_example` returns JSON specs; it does not render images or videos.
- Direct point-data mode uses simple Unity-side grid splatting.
- CSV-to-raw mode uses Unity-side grid splatting and normalization for quick import and API integration.
- High-quality interpolation and smoothing should still use the Python preprocessing pipeline to generate `.raw/.ini` files.
- Some optional config fields, such as transfer-function preset names, are stored for API compatibility but are not fully connected to every original UI/controller path.
