#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Mapify.Editor
{
    /// <summary>
    ///     The base game objects and materials that stand-ins can be made of.
    ///     The list is made from the installed game and kept in the Library folder of the project.
    /// </summary>
    public static class VanillaCatalogue
    {
        [Serializable]
        public class Entry
        {
            public string category;
            public string key;
            public string objectName;
            public string signature;
            public Bounds bounds;
            public Vector3 scale;
            public bool isSolid;
            public List<Part> parts = new List<Part>();
        }

        /// <summary>
        ///     Where a mesh of an object is in the data files of the game.
        /// </summary>
        [Serializable]
        public struct Part
        {
            public string file;
            public long offset;
            public int size;
            public Matrix4x4 matrix;
        }

        /// <summary>
        ///     Tells if a data file of the game has changed since the scan.
        /// </summary>
        [Serializable]
        public struct FileState
        {
            public string file;
            public long size;
            public long writeTime;

            public FileState(string dataPath, string file)
            {
                var info = new FileInfo(Path.Combine(dataPath, file));
                this.file = file;
                size = info.Exists ? info.Length : 0;
                writeTime = info.Exists ? info.LastWriteTimeUtc.Ticks : 0;
            }
        }

        [Serializable]
        public class Data
        {
            public int version = VERSION;
            public List<FileState> files = new List<FileState>();
            public List<Entry> entries = new List<Entry>();
            public List<string> materials = new List<string>();
        }

        // Increase this when the scanner finds other objects or the format of the list changes.
        private const int VERSION = 2;
        private const string CACHE_PATH = "Library/Mapify/BaseGameAssets.json";
        private const string DATA_PATH_KEY = "Mapify.Vanilla.GameDataPath";
        private const string DATA_FOLDER = "DerailValley_Data";

        private static Data data;
        private static Dictionary<string, Entry> entriesById;
        private static HashSet<string> materials;
        private static bool checkedGame;
        private static string problem;

        /// <summary>
        ///     The DerailValley_Data folder, or null if it wasn't found.
        /// </summary>
        public static string DataPath {
            get {
                string saved = EditorPrefs.GetString(DATA_PATH_KEY);
                if (Directory.Exists(saved)) return saved;
                // Debug exports usually go to the Mods folder of the game.
                string exportPath = MapExporter.LastDebugExportPath;
                if (string.IsNullOrEmpty(exportPath)) return null;
                string dataPath = Path.GetFullPath(Path.Combine(exportPath, "../..", DATA_FOLDER));
                return Directory.Exists(dataPath) ? dataPath : null;
            }
            set {
                string dataFolder = Path.Combine(value, DATA_FOLDER);
                EditorPrefs.SetString(DATA_PATH_KEY, Directory.Exists(dataFolder) ? dataFolder : value);
                CheckAgain();
            }
        }

        public static IReadOnlyCollection<Entry> Entries {
            get {
                Load();
                return entriesById.Values;
            }
        }

        public static IReadOnlyCollection<string> Materials {
            get {
                Load();
                return materials;
            }
        }

        /// <summary>
        ///     Why the list doesn't fit the installed game, or null if it does.
        /// </summary>
        public static string Problem {
            get {
                if (!checkedGame)
                {
                    problem = FindProblem();
                    checkedGame = true;
                }

                return problem;
            }
        }

        public static Entry Find(VanillaStandIn standIn)
        {
            Load();
            return entriesById.TryGetValue(standIn.AssetId, out Entry entry) ? entry : null;
        }

        /// <summary>
        ///     Looks at the files of the game again the next time <see cref="Problem" /> is needed.
        /// </summary>
        public static void CheckAgain()
        {
            checkedGame = false;
            VanillaPreviews.Clear();
        }

        /// <summary>
        ///     Makes the list from the installed game, with a progress bar.
        /// </summary>
        /// <returns>False if it was cancelled</returns>
        public static bool Scan()
        {
            try
            {
                using (var cancellation = new CancellationTokenSource())
                {
                    var scanner = new VanillaScanner(DataPath, cancellation.Token);
                    Task<Data> scan = Task.Run(scanner.Scan);
                    while (!((IAsyncResult)scan).AsyncWaitHandle.WaitOne(100))
                        if (EditorUtility.DisplayCancelableProgressBar("Mapify", "Searching Derail Valley for objects", scanner.Progress))
                            cancellation.Cancel();
                    Use(scan.GetAwaiter().GetResult());
                }
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(CACHE_PATH));
            File.WriteAllText(CACHE_PATH, JsonUtility.ToJson(data));
            CheckAgain();
            return true;
        }

        private static string FindProblem()
        {
            Load();
            string dataPath = DataPath;
            if (dataPath == null)
                return "Derail Valley was not found.";
            if (data.entries.Count == 0)
                return "Mapify needs to search your Derail Valley installation for objects first.";
            if (data.files.Any(f => !f.Equals(new FileState(dataPath, f.file))))
                return "Derail Valley has changed since the last search, so its objects are shown as boxes.";
            return null;
        }

        private static void Load()
        {
            if (data != null) return;

            Data saved = null;
            try
            {
                if (File.Exists(CACHE_PATH))
                    saved = JsonUtility.FromJson<Data>(File.ReadAllText(CACHE_PATH));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Failed to read {CACHE_PATH}: {e.Message}");
            }

            Use(saved?.version == VERSION ? saved : new Data());
        }

        private static void Use(Data newData)
        {
            data = newData;
            entriesById = newData.entries.ToDictionary(e => VanillaStandIn.MakeId(e.objectName, e.signature));
            materials = new HashSet<string>(newData.materials);
        }
    }
}
#endif
