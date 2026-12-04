using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace raspichu.vrc_tools.editor
{
    public class MaterialReplacerWindow : EditorWindow
    {
        private List<GameObject> targetObjects = new List<GameObject> { null };

        // Tracks all usages of each material
        private Dictionary<Material, List<MaterialUsage>> materialUsages =
            new Dictionary<Material, List<MaterialUsage>>();

        // Current replacements
        private Dictionary<Material, Material> materialMap = new Dictionary<Material, Material>();

        private Vector2 scroll;

        private GUIStyle headerStyle;
        private GUIStyle assetStyle;
        private GUIStyle buttonStyle;

        SerializedObject so;
        SerializedProperty targetsProp;

        private void OnEnable()
        {
            so = new SerializedObject(this);
            targetsProp = so.FindProperty("targetObjects");
        }

        private class MaterialUsage
        {
            public SkinnedMeshRenderer renderer;
            public int index;
            public Material originalMaterial;
        }

        [MenuItem("Tools/Pichu/Material replacer", false, 20)]
        private static void OpenWindowFromTopMenu()
        {
            var selected = Selection.gameObjects.ToList();
            ShowWindow(selected);
        }

        [MenuItem("GameObject/Pichu/Material replacer", false, 20)]
        private static void OpenWindowFromContext(MenuCommand command)
        {
            // var selected = new List<GameObject> { command.context as GameObject };
            var selected = Selection.gameObjects.ToList();
            if (selected.Count == 0 && command.context is GameObject go)
            {
                selected.Add(go);
            }
            ShowWindow(selected);
        }

        private static void ShowWindow(List<GameObject> objs)
        {
            var window = MaterialReplacerWindow.GetWindow<MaterialReplacerWindow>(
                "Material Replacer"
            );
            window.targetObjects = objs;
            window.FindMaterials();
        }

        private void FindMaterials()
        {
            if (targetObjects.Count == 0)
                targetObjects.Add(null);

            materialUsages.Clear();
            materialMap.Clear();

            foreach (var obj in targetObjects)
            {
                if (obj == null)
                    continue;

                var renderers = obj.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach (var renderer in renderers)
                {
                    var mats = renderer.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var mat = mats[i];
                        if (mat == null)
                            continue;

                        if (!materialUsages.ContainsKey(mat))
                        {
                            materialUsages[mat] = new List<MaterialUsage>();
                            materialMap[mat] = null;
                        }

                        materialUsages[mat]
                            .Add(
                                new MaterialUsage
                                {
                                    renderer = renderer,
                                    index = i,
                                    originalMaterial = mat,
                                }
                            );
                    }
                }
            }
        }

        private void EnsureStyles()
        {
            if (headerStyle == null)
                headerStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 14,
                    richText = true,
                };
            if (assetStyle == null)
                assetStyle = new GUIStyle(EditorStyles.label) { wordWrap = true };
            if (buttonStyle == null)
                buttonStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
        }

        private void OnGUI()
        {
            Event evt = Event.current;

            EnsureStyles();

            EditorGUILayout.HelpBox(
                "Add an avatar or GameObject to Targets to list materials on its skinned meshes, "
                    + "including children. Assign a material in Replace to update every matching slot immediately.",
                MessageType.Info
            );

            Rect dropArea = EditorGUILayout.GetControlRect(false, 20, GUILayout.ExpandWidth(true));
            GUI.Label(dropArea, "Targets <size=10>(drag and drop)</size>", headerStyle);

            if (
                (evt.type == EventType.DragUpdated || evt.type == EventType.DragPerform)
                && dropArea.Contains(evt.mousePosition)
            )
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;

                if (evt.type == EventType.DragPerform)
                {
                    DragAndDrop.AcceptDrag();
                    // Empty targets
                    targetObjects = new List<GameObject>();
                    foreach (Object dragged in DragAndDrop.objectReferences)
                    {
                        GameObject go = dragged as GameObject;
                        targetObjects.Add(go);
                    }
                    FindMaterials();
                }
                evt.Use();
            }

            int removeIndex = -1;
            bool changed = false;

            for (int i = 0; i < targetObjects.Count; i++)
            {
                EditorGUILayout.BeginHorizontal();

                GameObject newTarget = (GameObject)
                    EditorGUILayout.ObjectField(targetObjects[i], typeof(GameObject), true);
                if (newTarget != targetObjects[i])
                {
                    targetObjects[i] = newTarget;
                    changed = true;
                }

                if (i == targetObjects.Count - 1)
                {
                    if (GUILayout.Button("+", GUILayout.Width(30)))
                    {
                        targetObjects.Add(null);
                        changed = true;
                    }
                }

                if (GUILayout.Button("X", GUILayout.Width(20)))
                {
                    removeIndex = i;
                    changed = true;
                }

                EditorGUILayout.EndHorizontal();
            }

            if (removeIndex >= 0)
                targetObjects.RemoveAt(removeIndex);

            if (changed)
                FindMaterials(); // Reload if something changes

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Refresh Materials"))
                FindMaterials();

            // --- Select All Original Materials Button ---
            EditorGUI.BeginDisabledGroup(materialUsages.Count == 0);
            if (GUILayout.Button("Select All Original Materials", buttonStyle))
            {
                SelectAllOriginalMaterials();
            }
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();

            scroll = EditorGUILayout.BeginScrollView(scroll);

            bool stackMaterialFields = position.width < 480;
            foreach (var originalMat in materialUsages.Keys.ToList())
            {
                EditorGUILayout.BeginVertical("box");
                EditorGUILayout.BeginHorizontal();

                // Original Material (disabled)
                EditorGUILayout.LabelField("Original", GUILayout.Width(60));
                EditorGUI.BeginDisabledGroup(true);
                EditorGUILayout.ObjectField(
                    originalMat,
                    typeof(Material),
                    false,
                    stackMaterialFields ? GUILayout.ExpandWidth(true) : GUILayout.Width(180)
                );
                EditorGUI.EndDisabledGroup();

                if (stackMaterialFields)
                {
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                }
                else
                {
                    EditorGUILayout.Space(10);
                }

                // Replacement Material
                EditorGUILayout.LabelField("Replace", GUILayout.Width(60));
                var newMat = (Material)
                    EditorGUILayout.ObjectField(
                        materialMap[originalMat],
                        typeof(Material),
                        false,
                        GUILayout.ExpandWidth(true)
                    );
                if (newMat != materialMap[originalMat])
                {
                    materialMap[originalMat] = newMat;
                    Debug.Log($"Replacing {originalMat.name} -> {newMat?.name}");
                    ReplaceMaterial(originalMat, newMat);
                }

                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                EditorGUILayout.Space(2);
            }

            EditorGUILayout.EndScrollView();
        }

        private void SelectAllOriginalMaterials()
        {
            // Gather all materials from the dictionary keys and filter out nulls/built-in defaults
            Object[] assetsToSelect = materialUsages
                .Keys.Where(mat => mat != null && AssetDatabase.Contains(mat))
                .Cast<Object>()
                .ToArray();

            if (assetsToSelect.Length > 0)
            {
                // Force Unity's project selection to these objects
                Selection.objects = assetsToSelect;
                // Ping the first object to auto-scroll the Project view to it
                EditorGUIUtility.PingObject(assetsToSelect[0]);
            }
            else
            {
                Debug.LogWarning("No project-saved materials found to select.");
            }
        }

        private void ReplaceMaterial(Material original, Material replacement)
        {
            if (!materialUsages.ContainsKey(original) || replacement == null)
                return;

            foreach (var usage in materialUsages[original])
            {
                var mats = usage.renderer.sharedMaterials;
                if (mats[usage.index] != replacement)
                {
                    Undo.RecordObject(usage.renderer, "Replace Material");
                    mats[usage.index] = replacement;
                    usage.renderer.sharedMaterials = mats;
                    EditorUtility.SetDirty(usage.renderer);
                }
            }
        }
    }
}
