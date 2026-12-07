using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace raspichu.vrc_tools.editor
{
    [InitializeOnLoad]
    public class AutoPackageSorter : AssetPostprocessor
    {
        private static List<string> accumulatedAssets = new List<string>();
        private static bool isImportingPackage = false;
        private static HashSet<string> preImportFolders = new HashSet<string>();
        private static Queue<(
            string name,
            string[] rootItems,
            string boothUrl,
            string category,
            string customFolder
        )> importQueue = new Queue<(string, string[], string, string, string)>();

        public const string PendingBoothUrlSessionKey = "Pichu_PackageSorter_PendingBoothUrl";
        public const string PendingCategorySessionKey = "Pichu_PackageSorter_PendingCategory";
        public const string PendingCustomFolderSessionKey = "Pichu_PackageSorter_PendingCustomFolder";
        public const string PendingPackageNameSessionKey = "Pichu_PackageSorter_PendingPackageName";
        public const string PackageBoothUrlSessionKeyPrefix = "Pichu_PackageSorter_BoothUrl_";
        public const string PackageCategorySessionKeyPrefix = "Pichu_PackageSorter_Category_";
        public const string PackageCustomFolderSessionKeyPrefix = "Pichu_PackageSorter_CustomFolder_";

        // Sequential batch state. ProcessNextBatch fires each import one at a time;
        // importPackageCompleted drives the next one, preventing shared-state interleaving.
        private static readonly Queue<(string path, string folder, string boothUrl)> pendingBatch =
            new Queue<(string, string, string)>();
        private static string currentBatchFolder;
        private static string currentBatchBoothUrl;
        private static HashSet<string> currentBatchSnapshot;
        private static bool isBatchActive;

        static AutoPackageSorter()
        {
            AssetDatabase.importPackageStarted += OnPackageImportStarted;
            AssetDatabase.importPackageCompleted += OnPackageImported;
            AssetDatabase.importPackageCancelled += OnPackageImportCancelled;
            AssetDatabase.importPackageFailed += OnPackageImportFailed;
        }

        /// <summary>
        /// Registers an optional Booth URL for an upcoming AssetDatabase.ImportPackage call.
        /// When packageNameOrPath is provided (full path, file name, or package name), the URL is
        /// scoped to that package; otherwise it applies to the very next non-batch import.
        /// Automatically cleared on completion, cancellation, failure, or consumption in SetPackage.
        /// </summary>
        public static void SetPendingPackageBoothUrl(string boothUrl, string packageNameOrPath = null)
        {
            if (string.IsNullOrWhiteSpace(boothUrl))
            {
                ClearPendingPackageBoothUrl(packageNameOrPath);
                return;
            }

            string trimmedUrl = boothUrl.Trim();
            string normalized = NormalizePackageName(packageNameOrPath);

            if (!string.IsNullOrEmpty(normalized))
            {
                ClearPrefixedKeys(PackageBoothUrlSessionKeyPrefix, normalized);
                SessionState.SetString(PackageBoothUrlSessionKeyPrefix + normalized, trimmedUrl);
            }
            else
            {
                SessionState.SetString(PendingBoothUrlSessionKey, trimmedUrl);
                SessionState.EraseString(PendingPackageNameSessionKey);
            }
        }

        /// <summary>
        /// Clears any pending Booth URL registered for packageNameOrPath, or the generic next-import
        /// entry when packageNameOrPath is null or empty.
        /// </summary>
        public static void ClearPendingPackageBoothUrl(string packageNameOrPath = null)
        {
            string normalized = NormalizePackageName(packageNameOrPath);
            if (!string.IsNullOrEmpty(normalized))
            {
                ClearPrefixedKeys(PackageBoothUrlSessionKeyPrefix, normalized);

                if (IsPendingPackageMatch(normalized))
                {
                    SessionState.EraseString(PendingBoothUrlSessionKey);
                    ErasePendingPackageNameIfNoGenericPending();
                }
            }
            else
            {
                SessionState.EraseString(PendingBoothUrlSessionKey);
                ErasePendingPackageNameIfNoGenericPending();
            }
        }

        /// <summary>
        /// Registers an optional destination category (e.g. "Clothes", "Models", "Shaders",
        /// "Scripts", "Hair", "Other", "Custom", or a custom folder name) for an upcoming
        /// AssetDatabase.ImportPackage call. When packageNameOrPath is provided, the category is
        /// scoped to that package; otherwise it applies to the very next non-batch import.
        /// Automatically cleared on completion, cancellation, failure, or consumption in SetPackage.
        /// </summary>
        public static void SetPendingPackageCategory(
            string category,
            string packageNameOrPath = null,
            string customFolder = null
        )
        {
            var (resolvedCategory, resolvedCustomFolder) = ResolveCategoryAndCustomFolder(
                category,
                customFolder
            );
            if (string.IsNullOrEmpty(resolvedCategory))
            {
                ClearPendingPackageCategory(packageNameOrPath);
                return;
            }

            string normalized = NormalizePackageName(packageNameOrPath);
            if (!string.IsNullOrEmpty(normalized))
            {
                ClearPrefixedKeys(PackageCategorySessionKeyPrefix, normalized);
                ClearPrefixedKeys(PackageCustomFolderSessionKeyPrefix, normalized);
                SessionState.SetString(PackageCategorySessionKeyPrefix + normalized, resolvedCategory);
                if (!string.IsNullOrEmpty(resolvedCustomFolder))
                    SessionState.SetString(
                        PackageCustomFolderSessionKeyPrefix + normalized,
                        resolvedCustomFolder
                    );
            }
            else
            {
                SessionState.SetString(PendingCategorySessionKey, resolvedCategory);
                if (!string.IsNullOrEmpty(resolvedCustomFolder))
                    SessionState.SetString(PendingCustomFolderSessionKey, resolvedCustomFolder);
                else
                    SessionState.EraseString(PendingCustomFolderSessionKey);
                SessionState.EraseString(PendingPackageNameSessionKey);
            }
        }

        /// <summary>
        /// Clears any pending destination category and custom folder registered for
        /// packageNameOrPath, or the generic next-import entries when packageNameOrPath is null or empty.
        /// </summary>
        public static void ClearPendingPackageCategory(string packageNameOrPath = null)
        {
            string normalized = NormalizePackageName(packageNameOrPath);
            if (!string.IsNullOrEmpty(normalized))
            {
                ClearPrefixedKeys(PackageCategorySessionKeyPrefix, normalized);
                ClearPrefixedKeys(PackageCustomFolderSessionKeyPrefix, normalized);

                if (IsPendingPackageMatch(normalized))
                {
                    SessionState.EraseString(PendingCategorySessionKey);
                    SessionState.EraseString(PendingCustomFolderSessionKey);
                    ErasePendingPackageNameIfNoGenericPending();
                }
            }
            else
            {
                SessionState.EraseString(PendingCategorySessionKey);
                SessionState.EraseString(PendingCustomFolderSessionKey);
                ErasePendingPackageNameIfNoGenericPending();
            }
        }

        /// <summary>
        /// Convenience helper to register any non-null external metadata parameters (Booth URL,
        /// destination category, and/or custom folder) for an upcoming AssetDatabase.ImportPackage call.
        /// </summary>
        public static void SetPendingPackageMetadata(
            string boothUrl = null,
            string category = null,
            string packageNameOrPath = null,
            string customFolder = null
        )
        {
            if (boothUrl != null)
                SetPendingPackageBoothUrl(boothUrl, packageNameOrPath);

            if (category != null || customFolder != null)
                SetPendingPackageCategory(category, packageNameOrPath, customFolder);
        }

        /// <summary>
        /// Clears all pending external metadata (Booth URL, category, and custom folder) for
        /// packageNameOrPath, or the generic next-import entries when packageNameOrPath is null or empty.
        /// </summary>
        public static void ClearPendingPackageMetadata(string packageNameOrPath = null)
        {
            ClearPendingPackageBoothUrl(packageNameOrPath);
            ClearPendingPackageCategory(packageNameOrPath);
        }

        internal static string NormalizePackageName(string packageNameOrPath)
        {
            if (string.IsNullOrWhiteSpace(packageNameOrPath))
                return string.Empty;

            string name = packageNameOrPath.Trim();
            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0)
                name = Path.GetFileName(name);

            const string ext = ".unitypackage";
            if (name.EndsWith(ext, System.StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - ext.Length);

            return name;
        }

        internal static string NormalizeCustomFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
                return null;

            string clean = folder.Trim().Replace("\\", "/").Trim('/');
            const string assetsPrefix = "Assets/";
            if (clean.StartsWith(assetsPrefix, System.StringComparison.OrdinalIgnoreCase))
                clean = clean.Substring(assetsPrefix.Length).Trim('/');

            if (
                string.IsNullOrEmpty(clean)
                || string.Equals(clean, "Assets", System.StringComparison.OrdinalIgnoreCase)
            )
                return null;

            return clean;
        }

        internal static (string category, string customFolder) ResolveCategoryAndCustomFolder(
            string rawCategory,
            string rawCustomFolder
        )
        {
            string cleanCustom = NormalizeCustomFolder(rawCustomFolder);
            string cleanCategory = NormalizeCustomFolder(rawCategory);

            if (string.IsNullOrEmpty(cleanCategory))
            {
                return string.IsNullOrEmpty(cleanCustom)
                    ? (null, null)
                    : ("Custom", cleanCustom);
            }

            foreach (var known in PackageSorterCategories.Categories)
            {
                if (string.Equals(cleanCategory, known, System.StringComparison.OrdinalIgnoreCase))
                {
                    return known == "Custom"
                        ? ("Custom", cleanCustom)
                        : (known, null);
                }

                if (
                    known != "Custom"
                    && string.Equals(
                        cleanCategory,
                        $"__{known}__",
                        System.StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    return (known, null);
                }
            }

            return ("Custom", !string.IsNullOrEmpty(cleanCustom) ? cleanCustom : cleanCategory);
        }

        private static void ClearPrefixedKeys(string prefix, string normalizedPackageName)
        {
            SessionState.EraseString(prefix + normalizedPackageName);
            string lower = normalizedPackageName.ToLowerInvariant();
            if (lower != normalizedPackageName)
                SessionState.EraseString(prefix + lower);
        }

        private static bool TryConsumePrefixedKey(
            string prefix,
            string normalizedPackageName,
            out string value
        )
        {
            value = null;
            bool foundAny = false;

            string exactKey = prefix + normalizedPackageName;
            string exactVal = SessionState.GetString(exactKey, null);
            if (!string.IsNullOrEmpty(exactVal))
            {
                foundAny = true;
                if (!string.IsNullOrWhiteSpace(exactVal))
                    value = exactVal.Trim();
                SessionState.EraseString(exactKey);
            }

            string lower = normalizedPackageName.ToLowerInvariant();
            if (lower != normalizedPackageName)
            {
                string lowerKey = prefix + lower;
                string lowerVal = SessionState.GetString(lowerKey, null);
                if (!string.IsNullOrEmpty(lowerVal))
                {
                    foundAny = true;
                    if (string.IsNullOrEmpty(value) && !string.IsNullOrWhiteSpace(lowerVal))
                        value = lowerVal.Trim();
                    SessionState.EraseString(lowerKey);
                }
            }

            return foundAny;
        }

        private static bool IsPendingPackageMatch(string normalizedPackageName)
        {
            if (string.IsNullOrEmpty(normalizedPackageName))
                return false;

            string pendingPkg = SessionState.GetString(PendingPackageNameSessionKey, null);
            return !string.IsNullOrEmpty(pendingPkg)
                && string.Equals(
                    NormalizePackageName(pendingPkg),
                    normalizedPackageName,
                    System.StringComparison.OrdinalIgnoreCase
                );
        }

        private static void ErasePendingPackageNameIfNoGenericPending()
        {
            if (
                string.IsNullOrWhiteSpace(SessionState.GetString(PendingBoothUrlSessionKey, null))
                && string.IsNullOrWhiteSpace(SessionState.GetString(PendingCategorySessionKey, null))
                && string.IsNullOrWhiteSpace(
                    SessionState.GetString(PendingCustomFolderSessionKey, null)
                )
            )
            {
                SessionState.EraseString(PendingPackageNameSessionKey);
            }
        }

        internal static string ConsumePendingBoothUrl(string packageName)
        {
            string normalized = NormalizePackageName(packageName);
            string resolved = null;

            if (
                !string.IsNullOrEmpty(normalized)
                && TryConsumePrefixedKey(
                    PackageBoothUrlSessionKeyPrefix,
                    normalized,
                    out string scopedVal
                )
            )
            {
                resolved = scopedVal;
            }

            string pendingUrl = SessionState.GetString(PendingBoothUrlSessionKey, null);
            string pendingPkg = SessionState.GetString(PendingPackageNameSessionKey, null);

            if (!string.IsNullOrEmpty(pendingPkg))
            {
                if (IsPendingPackageMatch(normalized))
                {
                    if (string.IsNullOrEmpty(resolved) && !string.IsNullOrWhiteSpace(pendingUrl))
                        resolved = pendingUrl.Trim();
                    SessionState.EraseString(PendingBoothUrlSessionKey);
                    ErasePendingPackageNameIfNoGenericPending();
                }
            }
            else if (!string.IsNullOrWhiteSpace(pendingUrl))
            {
                if (string.IsNullOrEmpty(resolved))
                {
                    resolved = pendingUrl.Trim();
                    SessionState.EraseString(PendingBoothUrlSessionKey);
                }
            }

            return resolved;
        }

        internal static (string category, string customFolder) ConsumePendingCategory(
            string packageName
        )
        {
            string normalized = NormalizePackageName(packageName);
            string rawCategory = null;
            string rawCustomFolder = null;
            bool consumedScopedKey = false;

            if (!string.IsNullOrEmpty(normalized))
            {
                if (
                    TryConsumePrefixedKey(
                        PackageCategorySessionKeyPrefix,
                        normalized,
                        out string catVal
                    )
                )
                {
                    rawCategory = catVal;
                    consumedScopedKey = true;
                }

                if (
                    TryConsumePrefixedKey(
                        PackageCustomFolderSessionKeyPrefix,
                        normalized,
                        out string customVal
                    )
                )
                {
                    rawCustomFolder = customVal;
                    consumedScopedKey = true;
                }
            }

            string pendingCat = SessionState.GetString(PendingCategorySessionKey, null);
            string pendingCustom = SessionState.GetString(PendingCustomFolderSessionKey, null);
            string pendingPkg = SessionState.GetString(PendingPackageNameSessionKey, null);

            if (!string.IsNullOrEmpty(pendingPkg))
            {
                if (IsPendingPackageMatch(normalized))
                {
                    if (string.IsNullOrEmpty(rawCategory) && !string.IsNullOrWhiteSpace(pendingCat))
                        rawCategory = pendingCat.Trim();
                    if (
                        string.IsNullOrEmpty(rawCustomFolder)
                        && !string.IsNullOrWhiteSpace(pendingCustom)
                    )
                        rawCustomFolder = pendingCustom.Trim();

                    SessionState.EraseString(PendingCategorySessionKey);
                    SessionState.EraseString(PendingCustomFolderSessionKey);
                    ErasePendingPackageNameIfNoGenericPending();
                }
            }
            else if (
                !consumedScopedKey
                && (
                    !string.IsNullOrWhiteSpace(pendingCat)
                    || !string.IsNullOrWhiteSpace(pendingCustom)
                )
            )
            {
                if (!string.IsNullOrWhiteSpace(pendingCat))
                    rawCategory = pendingCat.Trim();
                if (!string.IsNullOrWhiteSpace(pendingCustom))
                    rawCustomFolder = pendingCustom.Trim();

                SessionState.EraseString(PendingCategorySessionKey);
                SessionState.EraseString(PendingCustomFolderSessionKey);
            }

            return ResolveCategoryAndCustomFolder(rawCategory, rawCustomFolder);
        }

        private static void OnPackageImportCancelled(string packageName)
        {
            isImportingPackage = false;
            accumulatedAssets.Clear();
            if (!isBatchActive)
            {
                ConsumePendingBoothUrl(packageName);
                ConsumePendingCategory(packageName);
            }
        }

        private static void OnPackageImportFailed(string packageName, string errorMessage)
        {
            isImportingPackage = false;
            accumulatedAssets.Clear();
            if (!isBatchActive)
            {
                ConsumePendingBoothUrl(packageName);
                ConsumePendingCategory(packageName);
            }
        }

        private static void OnPackageImportStarted(string packageName)
        {
            accumulatedAssets.Clear();
            isImportingPackage = true;
            preImportFolders = new HashSet<string>(
                Directory
                    .GetDirectories(Application.dataPath, "*", SearchOption.AllDirectories)
                    .Select(d =>
                        "Assets" + d.Substring(Application.dataPath.Length).Replace("\\", "/")
                    )
            );
        }

        static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths
        )
        {
            if (!isImportingPackage || !PackageSorterToggle.IsEnabled())
                return;

            foreach (var asset in importedAssets)
                accumulatedAssets.Add(asset);
        }

        private static void OnPackageImported(string packageName)
        {
            isImportingPackage = false;
            Debug.Log($"[PackageSorter] importPackageCompleted: '{packageName}' | isBatchActive={isBatchActive}");

            if (isBatchActive)
            {
                var snapshot = currentBatchSnapshot;
                var folder = currentBatchFolder;
                var boothUrl = currentBatchBoothUrl;
                currentBatchSnapshot = null;
                currentBatchFolder = null;
                currentBatchBoothUrl = null;
                accumulatedAssets.Clear();

                bool wantsSort = PackageSorterToggle.IsEnabled() && folder != null;
                bool wantsBooth = !string.IsNullOrEmpty(boothUrl);

                if (wantsSort || wantsBooth)
                {
                    var newItems = FindNewRootItemsFromSnapshot(snapshot);
                    Debug.Log($"[PackageSorter] Batch '{packageName}' → folder='{folder ?? "None"}' | newRoots=[{string.Join(", ", newItems)}]");

                    if (wantsSort && newItems.Length > 0 && !newItems.All(IsInsideCategory))
                        PerformSort(newItems, folder);

                    if (wantsBooth)
                        BoothFolderIconsBridge.RunOnImportedItems(newItems, folder, boothUrl);
                }
                else
                {
                    Debug.Log($"[PackageSorter] Batch '{packageName}' → folder=null (None), skipping sort");
                }

                ProcessNextBatch();
                return;
            }

            string pendingBoothUrl = ConsumePendingBoothUrl(packageName);
            var (pendingCategory, pendingCustomFolder) = ConsumePendingCategory(packageName);

            if (!PackageSorterToggle.IsEnabled())
            {
                accumulatedAssets.Clear();
                return;
            }

            var allAssets = accumulatedAssets.ToArray();
            accumulatedAssets.Clear();

            if (allAssets.Length == 0)
            {
                Debug.Log($"[PackageSorter] Manual '{packageName}' → no accumulated assets, skipping");
                return;
            }

            var items = GetItemsToSort(allAssets);
            Debug.Log($"[PackageSorter] Manual '{packageName}' → rootItems=[{string.Join(", ", items)}]");

            if (items.Length == 0)
                return;

            if (items.All(IsInsideCategory))
            {
                Debug.Log($"[PackageSorter] Manual '{packageName}' → all items already inside category, skipping");
                return;
            }

            importQueue.Enqueue(
                (
                    packageName,
                    items,
                    pendingBoothUrl ?? "",
                    pendingCategory ?? "",
                    pendingCustomFolder ?? ""
                )
            );

            if (!EditorWindow.HasOpenInstances<PackageSorterWindow>())
                ShowNextInQueue();
        }

        public static void StartBatch(IEnumerable<(string path, string folder, string boothUrl)> items)
        {
            foreach (var item in items)
                pendingBatch.Enqueue(item);
            Debug.Log($"[PackageSorter] StartBatch: {pendingBatch.Count} item(s) queued");
            if (!isBatchActive)
                ProcessNextBatch();
        }

        private static void ProcessNextBatch()
        {
            if (pendingBatch.Count == 0)
            {
                isBatchActive = false;
                Debug.Log("[PackageSorter] Batch complete");
                return;
            }

            // Force everything from the previous package (GUIDs included) to fully settle before
            // chaining into the next import - back-to-back ImportPackage calls within the same
            // callback may otherwise start before the asset database has fully committed the
            // previous package, causing cross-package references (e.g. clothing -> material) to
            // resolve as empty and get baked that way permanently.
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var (path, folder, boothUrl) = pendingBatch.Dequeue();
            currentBatchSnapshot = TakeFolderSnapshot();
            currentBatchFolder = folder;
            currentBatchBoothUrl = boothUrl;
            isBatchActive = true;
            Debug.Log($"[PackageSorter] ProcessNextBatch: importing '{Path.GetFileName(path)}' → folder='{folder ?? "None"}'");
            AssetDatabase.ImportPackage(path, false);
        }

        private static HashSet<string> TakeFolderSnapshot() =>
            new HashSet<string>(
                Directory.GetDirectories(Application.dataPath, "*", SearchOption.AllDirectories)
                    .Select(d => "Assets" + d.Substring(Application.dataPath.Length).Replace("\\", "/"))
            );

        private static string[] FindNewRootItemsFromSnapshot(HashSet<string> snapshot)
        {
            var current = TakeFolderSnapshot();
            var newFolders = new HashSet<string>(current.Except(snapshot));
            return newFolders
                .Where(f =>
                {
                    var parent = Path.GetDirectoryName(f)?.Replace("\\", "/");
                    return string.IsNullOrEmpty(parent) || !newFolders.Contains(parent);
                })
                .ToArray();
        }

        public static void ShowNextInQueue()
        {
            if (importQueue.Count == 0)
                return;

            var data = importQueue.Dequeue();

            // Filter out items that no longer exist (already moved by a previous sort)
            var validItems = data.rootItems.Where(item => AssetExists(item)).ToArray();

            if (validItems.Length == 0)
            {
                Debug.Log($"[PackageSorter] Skipping '{data.name}' — all items already moved.");
                ShowNextInQueue();
                return;
            }

            var window = EditorWindow.GetWindow<PackageSorterWindow>();
            window.titleContent = new GUIContent("Package Sorter");
            window.SetPackage(
                data.name,
                validItems,
                data.boothUrl,
                data.category,
                data.customFolder
            );
            window.Show();
        }

        private static string[] GetItemsToSort(string[] assets)
        {
            var items = new HashSet<string>();
            foreach (var asset in assets)
            {
                if (!asset.StartsWith("Assets/"))
                    continue;
                var item = FindNewRoot(asset);
                if (item != null)
                    items.Add(item);
            }
            return items.ToArray();
        }

        // Walks up the path to find the highest folder that didn't exist before the import.
        // e.g. if Assets/A/B existed and Assets/A/B/C/file.mat was imported, returns Assets/A/B/C
        private static string FindNewRoot(string assetPath)
        {
            var dir = Path.GetDirectoryName(assetPath)?.Replace("\\", "/");
            string newRoot = null;

            while (!string.IsNullOrEmpty(dir) && dir.StartsWith("Assets/"))
            {
                if (!preImportFolders.Contains(dir))
                    newRoot = dir;
                else
                    break;
                dir = Path.GetDirectoryName(dir)?.Replace("\\", "/");
            }

            // File placed directly inside a pre-existing folder — include the file itself
            if (newRoot == null && !AssetDatabase.IsValidFolder(assetPath))
                return assetPath;

            return newRoot;
        }

        public static bool IsInsideCategory(string assetPath)
        {
            return PackageSorterCategories
                .Categories.Where(c => c != "Custom")
                .Any(cat =>
                    assetPath == $"Assets/__{cat}__" || assetPath.StartsWith($"Assets/__{cat}__/")
                );
        }

        private static bool AssetExists(string assetPath)
        {
            var fullPath = Path.GetFullPath(assetPath);
            return File.Exists(fullPath) || Directory.Exists(fullPath);
        }

        public static void PerformSort(string[] items, string categoryFolder)
        {
            string cleanFolder = NormalizeCustomFolder(categoryFolder);
            if (string.IsNullOrEmpty(cleanFolder))
            {
                Debug.LogWarning("[PackageSorter] Skipping sort — destination folder is empty.");
                return;
            }

            string destRoot = $"Assets/{cleanFolder}";
            EnsureFolderExists(destRoot);

            var movedPaths = new List<string>();
            foreach (var item in items)
            {
                if (!AssetDatabase.IsValidFolder(item) && !File.Exists(Path.GetFullPath(item)))
                {
                    Debug.LogWarning($"[PackageSorter] Skipping missing item: {item}");
                    continue;
                }

                // Item is already the category folder itself or already sits inside it - e.g. a
                // custom folder name that happens to match the imported product's own top folder
                // name, or a re-import that merged straight into the existing category folder.
                // Prefixing destRoot again here would nest it inside itself (Assets/test/test).
                if (item == destRoot || item.StartsWith(destRoot + "/"))
                    continue;

                string relativePath = item.Substring("Assets/".Length);
                string destPath = $"{destRoot}/{relativePath}";

                if (item == destPath)
                    continue;

                EnsureFolderExists(Path.GetDirectoryName(destPath).Replace("\\", "/"));

                if (AssetDatabase.IsValidFolder(item) && AssetDatabase.IsValidFolder(destPath))
                {
                    // Destination folder already exists — merge contents rather than failing
                    MergeIntoFolder(item, destPath, movedPaths);
                }
                else
                {
                    string error = AssetDatabase.MoveAsset(item, destPath);
                    if (!string.IsNullOrEmpty(error))
                        Debug.LogError($"[PackageSorter] Failed to move {item} → {destPath}: {error}");
                    else
                    {
                        Debug.Log($"[PackageSorter] Moved {item} → {destPath}");
                        movedPaths.Add(destPath);
                    }
                }
            }

            AssetDatabase.Refresh();

            if (movedPaths.Count > 0)
            {
                var objects = movedPaths
                    .Select(p => AssetDatabase.LoadAssetAtPath<Object>(p))
                    .Where(o => o != null)
                    .ToArray();
                if (objects.Length > 0)
                {
                    Selection.objects = objects;
                    EditorGUIUtility.PingObject(objects[objects.Length - 1]);
                }
            }
        }

        public static void EnsureFolderExists(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath) || AssetDatabase.IsValidFolder(folderPath))
                return;
            var parent = Path.GetDirectoryName(folderPath).Replace("\\", "/");
            EnsureFolderExists(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folderPath));
        }

        // Moves all contents of source into dest recursively, merging where dest already exists.
        private static void MergeIntoFolder(string source, string dest, List<string> movedPaths)
        {
            string srcFull = Path.GetFullPath(Application.dataPath + source.Substring("Assets".Length));

            foreach (var subdirFull in Directory.GetDirectories(srcFull))
            {
                string name = Path.GetFileName(subdirFull);
                string srcSub = $"{source}/{name}";
                string dstSub = $"{dest}/{name}";
                if (AssetDatabase.IsValidFolder(dstSub))
                    MergeIntoFolder(srcSub, dstSub, movedPaths);
                else
                {
                    string err = AssetDatabase.MoveAsset(srcSub, dstSub);
                    if (string.IsNullOrEmpty(err)) { Debug.Log($"[PackageSorter] Moved {srcSub} → {dstSub}"); movedPaths.Add(dstSub); }
                    else Debug.LogError($"[PackageSorter] Failed to move {srcSub} → {dstSub}: {err}");
                }
            }

            foreach (var fileFull in Directory.GetFiles(srcFull).Where(f => !f.EndsWith(".meta")))
            {
                string name = Path.GetFileName(fileFull);
                string srcFile = $"{source}/{name}";
                string dstFile = $"{dest}/{name}";
                string err = AssetDatabase.MoveAsset(srcFile, dstFile);
                if (string.IsNullOrEmpty(err)) { Debug.Log($"[PackageSorter] Moved {srcFile} → {dstFile}"); movedPaths.Add(dstFile); }
                else Debug.LogError($"[PackageSorter] Failed to move {srcFile} → {dstFile}: {err}");
            }

            // Remove source folder if now empty (no non-meta entries)
            if (!Directory.GetFileSystemEntries(srcFull).Where(e => !e.EndsWith(".meta")).Any())
                AssetDatabase.DeleteAsset(source);
        }
    }

    public class PackageSorterWindow : EditorWindow
    {
        private string packageName;
        private string[] rootItems;
        private string selectedCategory;
        private string customFolderInput;
        private bool hasCategoryOverride;
        private bool hasCustomFolderOverride;
        private string boothUrl = "";
        private Vector2 scrollPos;

        private GUIStyle headerStyle;
        private GUIStyle itemStyle;
        private GUIStyle buttonStyle;

        private void OnEnable()
        {
            selectedCategory = PackageSorterToggle.GetLastSelectedCategory();
            customFolderInput = PackageSorterToggle.GetCustomFolder();
        }

        private void OnDestroy()
        {
            if (!hasCategoryOverride)
                PackageSorterToggle.SetLastSelectedCategory(selectedCategory);
            if (!hasCustomFolderOverride)
                PackageSorterToggle.SetCustomFolder(customFolderInput);
        }

        private void EnsureStyles()
        {
            if (headerStyle == null)
                headerStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 14 };
            if (itemStyle == null)
                itemStyle = new GUIStyle(EditorStyles.label) { wordWrap = true };
            if (buttonStyle == null)
                buttonStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
        }

        public void SetPackage(string name, string[] items)
        {
            SetPackage(name, items, null, null, null);
        }

        public void SetPackage(string name, string[] items, string initialBoothUrl)
        {
            SetPackage(name, items, initialBoothUrl, null, null);
        }

        public void SetPackage(
            string name,
            string[] items,
            string initialBoothUrl,
            string initialCategory,
            string initialCustomFolder = null
        )
        {
            packageName = AutoPackageSorter.NormalizePackageName(name);
            rootItems = items;
            boothUrl = initialBoothUrl != null
                ? initialBoothUrl.Trim()
                : (AutoPackageSorter.ConsumePendingBoothUrl(name) ?? "");

            string rawCategory = initialCategory;
            string rawCustomFolder = initialCustomFolder;
            if (initialCategory == null && initialCustomFolder == null)
                (rawCategory, rawCustomFolder) = AutoPackageSorter.ConsumePendingCategory(name);

            var (resolvedCategory, resolvedCustomFolder) =
                AutoPackageSorter.ResolveCategoryAndCustomFolder(rawCategory, rawCustomFolder);

            if (!string.IsNullOrEmpty(resolvedCategory))
            {
                selectedCategory = resolvedCategory;
                hasCategoryOverride = true;

                if (resolvedCategory == "Custom" && !string.IsNullOrEmpty(resolvedCustomFolder))
                {
                    customFolderInput = resolvedCustomFolder;
                    hasCustomFolderOverride = true;
                }
                else
                {
                    if (hasCustomFolderOverride || string.IsNullOrEmpty(customFolderInput))
                        customFolderInput = PackageSorterToggle.GetCustomFolder();
                    hasCustomFolderOverride = false;
                }
            }
            else
            {
                if (hasCategoryOverride || string.IsNullOrEmpty(selectedCategory))
                    selectedCategory = PackageSorterToggle.GetLastSelectedCategory();
                hasCategoryOverride = false;

                if (hasCustomFolderOverride || string.IsNullOrEmpty(customFolderInput))
                    customFolderInput = PackageSorterToggle.GetCustomFolder();
                hasCustomFolderOverride = false;
            }
        }

        void OnGUI()
        {
            if (string.IsNullOrEmpty(packageName))
            {
                EditorGUILayout.LabelField("No package detected.");
                return;
            }

            EnsureStyles();

            EditorGUILayout.LabelField("Package Imported:", packageName, headerStyle);
            EditorGUILayout.Space();

            var categories = PackageSorterCategories.Categories;
            int selectedIndex = System.Array.IndexOf(categories, selectedCategory);
            if (selectedIndex < 0)
                selectedIndex = 0;

            int newIndex = EditorGUILayout.Popup("Target Folder", selectedIndex, categories);
            if (newIndex != selectedIndex)
            {
                selectedCategory = categories[newIndex];
                hasCategoryOverride = false;
                PackageSorterToggle.SetLastSelectedCategory(selectedCategory);
            }

            if (selectedCategory == "Custom")
            {
                EditorGUI.BeginChangeCheck();
                customFolderInput = EditorGUILayout.TextField("Custom Folder", customFolderInput);
                if (EditorGUI.EndChangeCheck())
                    hasCustomFolderOverride = false;
            }

            EditorGUILayout.Space();

            if (BoothFolderIconsBridge.IsAvailable)
            {
                boothUrl = EditorGUILayout.TextField("Booth URL", boothUrl);
                EditorGUILayout.Space();
            }

            string categoryFolder = GetTargetCategoryFolder();

            EditorGUILayout.LabelField("Items to move:", headerStyle);
            scrollPos = EditorGUILayout.BeginScrollView(scrollPos, GUILayout.Height(150));
            foreach (var item in rootItems)
            {
                string relativePath = item.Substring("Assets/".Length);
                EditorGUILayout.LabelField(
                    $"{item}  →  Assets/{categoryFolder}/{relativePath}",
                    itemStyle
                );
            }
            EditorGUILayout.EndScrollView();

            EditorGUILayout.Space();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Sort Assets", buttonStyle, GUILayout.Height(30)))
                SortImportedAssets();
            if (GUILayout.Button("Cancel", buttonStyle, GUILayout.Height(30)))
                SkipSortAssets();
            EditorGUILayout.EndHorizontal();
        }

        private string GetTargetCategoryFolder()
        {
            if (selectedCategory == "Custom")
            {
                return AutoPackageSorter.NormalizeCustomFolder(customFolderInput)
                    ?? PackageSorterToggle.GetCustomFolder();
            }

            return $"__{selectedCategory}__";
        }

        void SortImportedAssets()
        {
            if (rootItems == null || rootItems.Length == 0)
                return;

            string categoryFolder = GetTargetCategoryFolder();
            AutoPackageSorter.PerformSort(rootItems, categoryFolder);
            BoothFolderIconsBridge.RunOnImportedItems(rootItems, categoryFolder, boothUrl);
            CloseAndContinue();
        }

        void SkipSortAssets()
        {
            BoothFolderIconsBridge.RunOnImportedItems(rootItems, null, boothUrl);
            CloseAndContinue();
        }

        private void CloseAndContinue()
        {
            packageName = null;
            AutoPackageSorter.ShowNextInQueue();
            if (string.IsNullOrEmpty(packageName))
                Close();
        }
    }

    public static class PackageSorterToggle
    {
        private const string PrefKey = "Pichu_SortPackage_Enabled";
        private const string CategoryPrefKey = "Pichu_SortPackage_LastCategory";
        private const string CustomFolderPrefKey = "Pichu_SortPackage_CustomFolder";

        [MenuItem("Tools/Pichu/Options/Enable Sort Imported Package")]
        private static void ToggleSortPackage()
        {
            bool current = IsEnabled();
            SetEnabled(!current);
        }

        [MenuItem("Tools/Pichu/Options/Enable Sort Imported Package", true)]
        private static bool ToggleSortPackageValidate()
        {
            Menu.SetChecked("Tools/Pichu/Options/Enable Sort Imported Package", IsEnabled());
            return true;
        }

        public static bool IsEnabled()
        {
            return EditorUserSettings.GetConfigValue(PrefKey) == "1";
        }

        public static void SetEnabled(bool value)
        {
            EditorUserSettings.SetConfigValue(PrefKey, value ? "1" : "0");
        }

        public static string GetLastSelectedCategory()
        {
            string lastCategory = EditorUserSettings.GetConfigValue(CategoryPrefKey);
            if (string.IsNullOrEmpty(lastCategory))
                return PackageSorterCategories.Categories.First();
            return lastCategory;
        }

        public static void SetLastSelectedCategory(string category)
        {
            if (!string.IsNullOrEmpty(category))
                EditorUserSettings.SetConfigValue(CategoryPrefKey, category);
        }

        public static string GetCustomFolder()
        {
            string custom = EditorUserSettings.GetConfigValue(CustomFolderPrefKey);
            if (string.IsNullOrEmpty(custom))
                return "CustomFolder";
            return custom;
        }

        public static void SetCustomFolder(string folder)
        {
            if (!string.IsNullOrEmpty(folder))
                EditorUserSettings.SetConfigValue(CustomFolderPrefKey, folder);
        }
    }

    public static class PackageSorterCategories
    {
        public static readonly string[] Categories = new string[]
        {
            "Clothes",
            "Models",
            "Shaders",
            "Scripts",
            "Hair",
            "Other",
            "Custom",
        };
    }
}
