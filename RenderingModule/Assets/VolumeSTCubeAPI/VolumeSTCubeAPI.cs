using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace UnityVolumeRendering
{
    public static class VolumeSTCubeAPI
    {
        private static readonly Dictionary<string, VolumeSTCubeView> views = new Dictionary<string, VolumeSTCubeView>();

        public static VolumeSTCubeView CreateView(VolumeSTCubeData data, VolumeSTCubeConfig config)
        {
            if (data == null || !data.Validate())
            {
                Debug.LogError("VolumeSTCubeAPI.CreateView failed: invalid data.");
                return null;
            }

            if (config == null)
                config = VolumeSTCubeConfig.Default(string.Empty);

            if (string.IsNullOrEmpty(config.viewId))
                config.viewId = string.IsNullOrEmpty(data.datasetName) ? System.Guid.NewGuid().ToString("N") : data.datasetName;

            if (string.IsNullOrEmpty(data.datasetName))
                data.datasetName = config.datasetName;

            if (views.ContainsKey(config.viewId))
                DestroyView(config.viewId);

            VolumeSTCubeView view;
            if (data.preprocessCsvToRaw)
            {
                if (!VolumeSTCubeCsvRawProcessor.TryProcess(data, config, out VolumeSTCubeData rawData))
                {
                    Debug.LogError("VolumeSTCubeAPI.CreateView failed: CSV preprocessing did not produce a raw dataset.");
                    return null;
                }

                view = VolumeSTCubeRuntimeLoader.LoadRawDataset(rawData, config);
                data = rawData;
            }
            else if (data.HasRawFiles())
            {
                view = VolumeSTCubeRuntimeLoader.LoadRawDataset(data, config);
            }
            else if (config.renderMode == VolumeSTCubeRenderMode.PointPreview)
            {
                view = VolumeSTCubeRuntimeLoader.LoadPointPreview(data, config);
            }
            else
            {
                view = VolumeSTCubeRuntimeLoader.LoadPointDataset(data, config);
            }

            if (view == null)
            {
                Debug.LogError($"VolumeSTCubeAPI.CreateView failed: loader returned null for viewId '{config.viewId}'.");
                return null;
            }

            views[config.viewId] = view;
            return view;
        }

        public static VolumeSTCubeView CreateViewFromJson(string json)
        {
            VolumeSTCubeJsonSpec spec = VolumeSTCubeJsonModels.FromJson(json);
            if (spec == null)
            {
                Debug.LogError("VolumeSTCubeAPI.CreateViewFromJson failed: JSON could not be parsed.");
                return null;
            }

            return CreateView(spec.ToData(), spec.ToConfig());
        }

        public static VolumeSTCubeView CreateViewFromCsv(string csvFilePath, VolumeSTCubeConfig config = null)
        {
            return CreateViewFromCsv(csvFilePath, "x", "y", "t", "variable", config);
        }

        public static VolumeSTCubeView CreateViewFromCsv(
            string csvFilePath,
            string xColumn,
            string yColumn,
            string tColumn,
            string variableColumn,
            VolumeSTCubeConfig config = null)
        {
            VolumeSTCubeData data = new VolumeSTCubeData
            {
                csvFilePath = csvFilePath,
                csvXColumn = xColumn,
                csvYColumn = yColumn,
                csvTColumn = tColumn,
                csvVariableColumn = variableColumn
            };

            if (config == null)
                config = VolumeSTCubeConfig.Default(System.Guid.NewGuid().ToString("N"));

            return CreateView(data, config);
        }

        public static VolumeSTCubeView CreateViewFromCsvRaw(string csvFilePath, VolumeSTCubeConfig config = null)
        {
            return CreateViewFromCsvRaw(csvFilePath, "x", "y", string.Empty, "z", config);
        }

        public static VolumeSTCubeView CreateViewFromGeoCsv(string csvFilePath, VolumeSTCubeConfig config = null)
        {
            return CreateViewFromCsvRaw(csvFilePath, "lng", "lat", string.Empty, "val", config);
        }

        public static VolumeSTCubeView CreateViewFromCsvRaw(
            string csvFilePath,
            string xColumn,
            string yColumn,
            string tColumn,
            string valueColumn,
            VolumeSTCubeConfig config = null)
        {
            VolumeSTCubeData data = new VolumeSTCubeData
            {
                csvFilePath = csvFilePath,
                csvXColumn = xColumn,
                csvYColumn = yColumn,
                csvTColumn = tColumn,
                csvVariableColumn = valueColumn,
                preprocessCsvToRaw = true
            };

            if (config == null)
                config = VolumeSTCubeConfig.Default(System.Guid.NewGuid().ToString("N"));

            return CreateView(data, config);
        }

        public static VolumeSTCubeView CreateViewFromRawDirectory(string rawDirectory, VolumeSTCubeConfig config = null)
        {
            if (string.IsNullOrEmpty(rawDirectory) || !Directory.Exists(rawDirectory))
            {
                Debug.LogError($"VolumeSTCubeAPI.CreateViewFromRawDirectory failed: directory does not exist: {rawDirectory}");
                return null;
            }

            List<string> rawFiles = Directory.GetFiles(rawDirectory, "*.raw", SearchOption.TopDirectoryOnly)
                .OrderBy(path => path, NaturalPathComparer.Instance)
                .ToList();

            if (rawFiles.Count == 0)
            {
                Debug.LogError($"VolumeSTCubeAPI.CreateViewFromRawDirectory failed: no .raw files were found in: {rawDirectory}");
                return null;
            }

            VolumeSTCubeData data = new VolumeSTCubeData
            {
                datasetName = Path.GetFileName(rawDirectory)
            };
            data.rawFilePaths.AddRange(rawFiles);
            for (int i = 0; i < rawFiles.Count; i++)
                data.iniFilePaths.Add(rawFiles[i] + ".ini");

            if (config == null)
                config = VolumeSTCubeConfig.Default(data.datasetName);

            config.datasetName = string.IsNullOrEmpty(config.datasetName) ? data.datasetName : config.datasetName;
            config.autoGroupUnderVolumeController = true;

            VolumeSTCubeOriginalSceneAdapter.ClearExistingVolumes(VolumeSTCubeOriginalSceneAdapter.EnsureController());
            return CreateView(data, config);
        }

        public static VolumeSTCubeView CreateViewFromPoints(
            IList<float> x,
            IList<float> y,
            IList<float> t,
            IList<float> variable,
            VolumeSTCubeConfig config = null)
        {
            VolumeSTCubeData data = new VolumeSTCubeData();
            CopyValues(x, data.x);
            CopyValues(y, data.y);
            CopyValues(t, data.t);
            CopyValues(variable, data.variable);

            if (config == null)
                config = VolumeSTCubeConfig.Default(System.Guid.NewGuid().ToString("N"));

            return CreateView(data, config);
        }

        public static bool UpdateView(string viewId, VolumeSTCubeData newData)
        {
            VolumeSTCubeView existing = GetView(viewId);
            if (existing == null)
            {
                Debug.LogError($"VolumeSTCubeAPI.UpdateView failed: viewId '{viewId}' was not found.");
                return false;
            }

            VolumeSTCubeConfig config = existing.config;
            DestroyView(viewId);
            return CreateView(newData, config) != null;
        }

        public static bool ApplyTimeFilter(string viewId, float tMin, float tMax)
        {
            VolumeSTCubeView view = GetView(viewId);
            if (view == null)
                return false;

            view.ApplyTimeFilter(tMin, tMax);
            return true;
        }

        public static bool SetVisible(string viewId, bool visible)
        {
            VolumeSTCubeView view = GetView(viewId);
            if (view == null)
                return false;

            view.SetVisible(visible);
            return true;
        }

        public static bool DestroyView(string viewId)
        {
            VolumeSTCubeView view = GetView(viewId);
            if (view == null)
                return false;

            view.Destroy();
            views.Remove(viewId);
            return true;
        }

        public static void ClearAll()
        {
            foreach (VolumeSTCubeView view in views.Values)
                view.Destroy();
            views.Clear();
        }

        public static VolumeSTCubeView GetView(string viewId)
        {
            if (string.IsNullOrEmpty(viewId))
                return null;

            VolumeSTCubeView view;
            views.TryGetValue(viewId, out view);
            return view;
        }

        private static void CopyValues(IList<float> source, List<float> target)
        {
            if (source == null)
                return;

            for (int i = 0; i < source.Count; i++)
                target.Add(source[i]);
        }

        private sealed class NaturalPathComparer : IComparer<string>
        {
            public static readonly NaturalPathComparer Instance = new NaturalPathComparer();

            public int Compare(string left, string right)
            {
                string a = Path.GetFileName(left);
                string b = Path.GetFileName(right);
                int ai = 0;
                int bi = 0;

                while (ai < a.Length && bi < b.Length)
                {
                    if (char.IsDigit(a[ai]) && char.IsDigit(b[bi]))
                    {
                        long av = ReadNumber(a, ref ai);
                        long bv = ReadNumber(b, ref bi);
                        int numberCompare = av.CompareTo(bv);
                        if (numberCompare != 0)
                            return numberCompare;
                    }
                    else
                    {
                        int charCompare = char.ToUpperInvariant(a[ai]).CompareTo(char.ToUpperInvariant(b[bi]));
                        if (charCompare != 0)
                            return charCompare;

                        ai++;
                        bi++;
                    }
                }

                return a.Length.CompareTo(b.Length);
            }

            private static long ReadNumber(string value, ref int index)
            {
                long result = 0;
                while (index < value.Length && char.IsDigit(value[index]))
                {
                    result = result * 10 + value[index] - '0';
                    index++;
                }

                return result;
            }
        }
    }
}
