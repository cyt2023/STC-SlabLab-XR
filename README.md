# 数据来源：[Google Drive 数据文件夹](https://drive.google.com/drive/folders/1YM0BodLTbHRy8Y4qby6m92QR1LFT0hOO?usp=sharing)

# VolumeSTCube Unity API Integration

本项目是在原始 **VolumeSTCube** 项目基础上整理出的 Unity API 集成版本。它保留了原项目的体渲染流程、场景、材质、Shader 和 `.raw/.ini` 数据导入方式，同时新增了一层可复用的 Unity 端 API，方便其他 Unity 脚本或本地工具通过 C#、CSV、JSON、已处理 raw 数据来创建时空体数据可视化。

- 原始项目：<https://github.com/Kapo-Huang/VolumeSTCube>
- 相关论文：<https://ieeexplore.ieee.org/document/10858751>

## 项目结构

```text
VolumeSTCube-Unity-API-Integration/
├── DataTransformationModule/   # Python 数据预处理流程
├── RenderingModule/            # Unity 工程
├── server_example/             # FastAPI 示例服务
├── docs/                       # API、测试计划和项目说明
└── README.md
```

### DataTransformationModule

`DataTransformationModule` 负责把点位时序数据处理成 Unity 可读取的体数据文件。

主要脚本：

- `exampleData/0_exampleDataMerge.py`：合并站点位置和时间序列数据，生成按时间片划分的 CSV。
- `1_KrigingInterpolation.py`：对经纬度点数据做投影、克里金插值、中国边界裁剪，并输出插值结果 JSON。
- `2_Smooth.py`：对三维时空体数据做平滑、归一化，并导出 Unity 使用的 `.raw` 和 `.raw.ini` 文件。

### RenderingModule

`RenderingModule` 是 Unity 工程目录。请在 Unity Hub 中直接打开该文件夹。

建议环境：

```text
Unity 2022.3 LTS
Windows
```

新增 API 位于：

```text
RenderingModule/Assets/VolumeSTCubeAPI/
```

核心入口类是：

```csharp
VolumeSTCubeAPI
```

## 输入数据要求

本项目主要面向中国区域上的时空体数据。原始预处理流程期望输入为带有地理坐标和观测值的点样本。

CSV 示例：

```csv
lng,lat,val
116.40,39.90,82
121.47,31.23,64
```

常用字段含义：

- `lng` / `longitude` / `x`：经度。
- `lat` / `latitude` / `y`：纬度。
- `val` / `value` / `z` / `variable`：观测变量，例如 AQI、浓度、含量、温度等。
- `t` / `time` / `time_index`：可选时间字段。原始 Python 流程通常用一个 CSV 表示一个时间片，例如 `LOC_AQI_0.csv`、`LOC_AQI_1.csv`。

注意：观测值不是空间 Z 坐标。最终体数据中的轴含义为：

```text
X 轴 = 经度方向
Y 轴 = 纬度方向
Z 轴 = 时间方向
voxel value = 处理后的变量值
```

## 数据处理流程

推荐使用原始高质量预处理路径：

```text
CSV 点样本
-> 经纬度 EPSG:4326 转投影坐标 EPSG:3857
-> 在中国区域范围内进行克里金插值
-> 网格扩展
-> 使用中国边界数据裁剪
-> 按时间片堆叠成三维体数据
-> 空间和时间平滑
-> uint8 归一化
-> 导出 Unity .raw/.raw.ini
-> 在 Unity 中导入并渲染
```

完整流程设置较重，运行时间可能较长，并且会在 `DataTransformationModule/InterpolateResult/` 下生成较大的中间 JSON 文件。快速验证时可以使用 Unity 菜单中的 quick 流程。

## Unity 中使用

打开 Unity 工程：

```text
RenderingModule
```

常用菜单入口：

```text
Volume Rendering > Load dataset > Run original Python preprocessing and import raw stack
Volume Rendering > Load dataset > Run QUICK original Python preprocessing test and import raw stack
Volume Rendering > Load dataset > Import raw stack with VolumeSTCube scene preset
Volume Rendering > Load dataset > Import single raw with VolumeSTCube scene preset
Volume Rendering > Load dataset > Import CSV dataset
Volume Rendering > Test > One-click API Smoke Test
```

如果希望复现原始论文或 demo 风格的中国地图、时间轴和体渲染效果，建议打开：

```text
RenderingModule/Assets/Scenes/mainScene.unity
```

然后使用：

```text
Volume Rendering > Load dataset > Import raw stack with VolumeSTCube scene preset
```

选择包含 `.raw` 和对应 `.raw.ini` 文件的目录即可。

## API 使用示例

在 Unity C# 脚本中引入命名空间：

```csharp
using UnityVolumeRendering;
```

### 从 JSON 创建视图

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromJson(json);
```

JSON 示例：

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

### 从 CSV 创建视图

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromCsv(
    "C:/path/to/data.csv",
    "longitude",
    "latitude",
    "time_index",
    "temperature",
    VolumeSTCubeConfig.Default("csv_point_dataset_view")
);
```

### 从已处理 raw 目录创建视图

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromRawDirectory(
    "C:/path/to/DataTransformationModule/UnityRawData",
    VolumeSTCubeConfig.Default("original_raw_stack")
);
```

### 从点数据列表创建视图

```csharp
VolumeSTCubeView view = VolumeSTCubeAPI.CreateViewFromPoints(
    xValues,
    yValues,
    tValues,
    variableValues,
    VolumeSTCubeConfig.Default("point_dataset_view")
);
```

## 快速测试

### Unity 一键测试

1. 用 Unity 打开 `RenderingModule`。
2. 点击菜单 `Volume Rendering > Test > One-click API Smoke Test`。
3. 确认场景中出现 `VolumeSTCubeView_one_click_point_test` 和 `VolumeRenderedObject`。
4. 如需清理测试对象，点击 `Volume Rendering > Test > Clear One-click Smoke Test`。

该测试使用内置点数据，不依赖外部 raw 文件，适合快速确认 API 是否可用。

### raw 数据测试

1. 打开 `RenderingModule/Assets/Scenes/mainScene.unity`。
2. 点击 `Volume Rendering > Load dataset > Import raw stack with VolumeSTCube scene preset`。
3. 选择包含 `.raw` 和 `.raw.ini` 的文件夹。
4. 确认体数据被导入到 `VolumeController` 下，并在 Scene 视图中可见。

## FastAPI 示例服务

`server_example` 目录提供了一个简单的 FastAPI 示例服务，用于返回可视化 JSON 配置。实际渲染仍然在 Unity 中完成。

```bash
cd server_example
pip install -r requirements.txt
uvicorn main:app --reload --host 0.0.0.0 --port 8000
```

Unity 端可通过 `VolumeSTCubeServerClient` 请求该服务。

## 依赖说明

Python 预处理流程通常需要以下依赖：

```text
geopandas
pykrige
pyproj
pandas
numpy
tqdm
```

可先进入 `DataTransformationModule`，再根据其中的 `requirements.txt` 安装依赖。

```bash
cd DataTransformationModule
pip install -r requirements.txt
```

## 文档

更多说明见 `docs/`：

- `docs/API_USAGE.md`：API 使用说明。
- `docs/API_LIMITATIONS.md`：当前限制。
- `docs/TEST_PLAN.md`：测试计划。
- `docs/PROJECT_STRUCTURE_SUMMARY.md`：项目结构说明。
- `docs/PROJECT_LOG.md`：项目记录。

## 说明

本仓库保留了原始 VolumeSTCube 的手动导入和渲染方式，同时新增统一 API 层，便于外部 Unity 脚本、JSON 配置、本地 CSV 数据和已处理 raw 数据接入同一套体渲染流程。
