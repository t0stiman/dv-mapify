#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mapify.Editor
{
    public class VanillaAssetsWindow : EditorWindow
    {
        private const string WINDOW_TITLE = "Base Game Assets";
        private const string ALL_OBJECTS = "All objects";
        private const string MATERIALS = "Materials";
        private const string MATERIAL_FOLDER = "Assets/BaseGameMaterials";

        private string[] categories;
        private int category;
        private string search = "";
        private Vector2 scrollPosition;
        private List<VanillaCatalogue.Entry> shownEntries;
        private List<string> shownMaterials;

        [MenuItem("Mapify/Base Game Assets")]
        private static void ShowWindow()
        {
            GetWindow<VanillaAssetsWindow>(WINDOW_TITLE);
        }

        private void OnEnable()
        {
            // The game may have been updated since the last time.
            VanillaCatalogue.CheckAgain();
            ShowCatalogue();
        }

        private void ShowCatalogue()
        {
            category = 0;
            categories = new[] { ALL_OBJECTS }
                .Concat(VanillaCatalogue.Entries.Select(e => e.category).Distinct().OrderBy(c => c))
                .Append(MATERIALS)
                .ToArray();
            Filter();
        }

        private void OnGUI()
        {
            EditorGUI.BeginChangeCheck();
            search = EditorGUILayout.TextField("Search", search);
            category = EditorGUILayout.Popup("Category", category, categories);
            if (EditorGUI.EndChangeCheck())
            {
                Filter();
                scrollPosition = Vector2.zero;
            }

            DrawGame();
            if (VanillaCatalogue.Entries.Count == 0) return;

            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
            if (categories[category] == MATERIALS)
                DrawMaterials();
            else
                DrawObjects();
            EditorGUILayout.EndScrollView();
        }

        private void Filter()
        {
            string wantedCategory = categories[category];
            shownEntries = VanillaCatalogue.Entries
                .Where(e => (wantedCategory == ALL_OBJECTS || e.category == wantedCategory) && MatchesSearch(e.key))
                .OrderBy(e => e.key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            shownMaterials = VanillaCatalogue.Materials
                .Where(MatchesSearch)
                .OrderBy(m => m, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private bool MatchesSearch(string text)
        {
            return text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void DrawGame()
        {
            if (VanillaCatalogue.Problem != null)
                EditorGUILayout.HelpBox(VanillaCatalogue.Problem, MessageType.Warning);

            EditorGUILayout.BeginHorizontal();
            bool scan = false;
            if (VanillaCatalogue.DataPath != null)
                scan = GUILayout.Button("Search the game for objects");
            bool select = GUILayout.Button("Select the DerailValley_Data folder");
            EditorGUILayout.EndHorizontal();

            // Both open another window, which isn't allowed inside of a layout group.
            if (scan)
                Scan();
            else if (select)
                SelectDataPath();
        }

        private void Scan()
        {
            try
            {
                if (VanillaCatalogue.Scan())
                    ShowCatalogue();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Mapify", $"Failed to search the game for objects: {e.GetBaseException().Message}", "Ok");
            }

            GUIUtility.ExitGUI();
        }

        private static void SelectDataPath()
        {
            string path = EditorUtility.OpenFolderPanel("Select the DerailValley_Data folder", VanillaCatalogue.DataPath ?? "", "");
            if (!string.IsNullOrWhiteSpace(path))
                VanillaCatalogue.DataPath = path;
            GUIUtility.ExitGUI();
        }

        private void DrawObjects()
        {
            if (shownEntries.Count == 0)
                EditorGUILayout.LabelField("No object matches your search.");

            // The default width cuts off the end of long names, which tells the variants apart.
            EditorGUIUtility.labelWidth = position.width / 2;
            foreach (VanillaCatalogue.Entry entry in shownEntries)
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Place", GUILayout.Width(50)))
                    Place(entry);
                Vector3 size = entry.bounds.size;
                EditorGUILayout.LabelField(entry.key, $"{size.x:F1} x {size.z:F1} m, {size.y:F1} m high{(entry.isSolid ? "" : ", no collision")}");
                EditorGUILayout.EndHorizontal();
            }

            EditorGUIUtility.labelWidth = 0;
        }

        private void DrawMaterials()
        {
            EditorGUILayout.HelpBox("Create makes a plain material for your own models. In the game it is replaced by the base game material.", MessageType.Info);
            if (shownMaterials.Count == 0)
                EditorGUILayout.LabelField("No material matches your search.");

            foreach (string materialName in shownMaterials)
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Create", GUILayout.Width(50)))
                    EditorGUIUtility.PingObject(CreateMaterial(materialName));
                EditorGUILayout.LabelField(materialName);
                EditorGUILayout.EndHorizontal();
            }
        }

        private static void Place(VanillaCatalogue.Entry entry)
        {
            Scene streamingScene = SceneManager.GetSceneByPath(Scenes.STREAMING);
            if (!streamingScene.isLoaded)
            {
                EditorUtility.DisplayDialog("Mapify", $"Open the scene {Scenes.STREAMING} first. Base game objects only work there.", "Ok");
                return;
            }

            Vector3 position = SceneView.lastActiveSceneView == null ? Vector3.zero : SceneView.lastActiveSceneView.pivot;
            if (Physics.Raycast(position + Vector3.up * 1000, Vector3.down, out RaycastHit hit, 3000))
                position = hit.point;

            VanillaStandIn standIn = CreateStandIn(entry, streamingScene, position);
            Undo.RegisterCreatedObjectUndo(standIn.gameObject, $"Place {entry.key}");
            EditorSceneManager.MarkSceneDirty(streamingScene);
            Selection.activeGameObject = standIn.gameObject;
        }

        public static VanillaStandIn CreateStandIn(VanillaCatalogue.Entry entry, Scene scene, Vector3 position)
        {
            var gameObject = new GameObject(entry.key);
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            gameObject.transform.position = position;
            var standIn = gameObject.AddComponent<VanillaStandIn>();
            standIn.objectName = entry.objectName;
            standIn.signature = entry.signature;
            standIn.objectScale = entry.scale;
            return standIn;
        }

        public static Material CreateMaterial(string vanillaName)
        {
            string path = $"{MATERIAL_FOLDER}/{VanillaStandIn.MATERIAL_PREFIX}{vanillaName}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Directory.CreateDirectory(MATERIAL_FOLDER);
            var material = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
#endif
