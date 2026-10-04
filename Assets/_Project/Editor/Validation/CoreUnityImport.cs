using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace Unomata.EditorValidation
{
    /// <summary>Explicit import of a verified generated library. Has no compile-time Core dependency.</summary>
    public static class CoreUnityImport
    {
        public const string AssetDirectory = "Assets/_Project/Plugins/Unomata.Core";
        public const string DllAssetPath = AssetDirectory + "/Unomata.Core.dll";
        public const string ManifestAssetPath = AssetDirectory + "/CoreBuildManifest.json";
        private static string RepoRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        [Serializable] public sealed class AssemblyInfo
        {
            public string name, version, targetFramework, mvid, sha256;
            public long sizeBytes;
            public string[] references;
        }
        [Serializable] public sealed class InputFile { public string path, sha256, kind; }
        [Serializable] public sealed class Manifest
        {
            public int schemaVersion, sourceCount;
            public string targetFramework, configuration, sdkVersion, inputFingerprint;
            public string[] buildOptions;
            public InputFile[] inputs;
            public AssemblyInfo assembly;
        }

        public static string Import(string powerShellExecutable)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Import requires idle Edit Mode.");
            string stage = Path.Combine(RepoRoot, ".utmp/core-unity/staging");
            RunVerification(powerShellExecutable, stage);
            Manifest manifest = ReadAndCheck(stage);
            byte[] dll = File.ReadAllBytes(Path.Combine(stage, "Unomata.Core.dll"));
            byte[] json = File.ReadAllBytes(Path.Combine(stage, "CoreBuildManifest.json"));
            string dllPath = Path.Combine(RepoRoot, DllAssetPath);
            string manifestPath = Path.Combine(RepoRoot, ManifestAssetPath);
            byte[] oldDll = File.Exists(dllPath) ? File.ReadAllBytes(dllPath) : null;
            byte[] oldManifest = File.Exists(manifestPath) ? File.ReadAllBytes(manifestPath) : null;
            if ((oldDll == null) != (oldManifest == null))
                throw new InvalidOperationException("Existing published DLL/manifest is incomplete. Repair explicitly before importing.");
            string oldGuid = AssetDatabase.AssetPathToGUID(DllAssetPath);
            EnsureFolder(AssetDirectory);
            try
            {
                // Only these generated files are replaced. Existing .meta files are preserved.
                AssetDatabase.StartAssetEditing();
                try { File.WriteAllBytes(dllPath, dll); File.WriteAllBytes(manifestPath, json); }
                finally { AssetDatabase.StopAssetEditing(); }
                AssetDatabase.ImportAsset(ManifestAssetPath, ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(DllAssetPath, ImportAssetOptions.ForceUpdate);
                var importer = AssetImporter.GetAtPath(DllAssetPath) as PluginImporter;
                if (importer == null || importer.isNativePlugin)
                    throw new InvalidOperationException("Expected a managed PluginImporter.");
                importer.SetCompatibleWithAnyPlatform(true);
                importer.SetCompatibleWithEditor(true);
                importer.SetExcludeEditorFromAnyPlatform(false);
                importer.SetEditorData("CPU", "AnyCPU");
                SetImporterFlag(importer, "IsExplicitlyReferenced", false);
                SetImporterFlag(importer, "ValidateReferences", true);
                importer.SaveAndReimport();
                AssetDatabase.SaveAssets();
                string guid = AssetDatabase.AssetPathToGUID(DllAssetPath);
                if (string.IsNullOrEmpty(guid) || (!string.IsNullOrEmpty(oldGuid) && oldGuid != guid))
                    throw new InvalidOperationException("Plugin GUID changed during import.");
                return JsonUtility.ToJson(new ImportReport
                {
                    status = "import-requested", guid = guid, mvid = manifest.assembly.mvid,
                    fingerprint = manifest.inputFingerprint,
                    message = "Wait for compilation/domain reload, then call ValidateLoaded."
                });
            }
            catch
            {
                if (oldDll != null)
                {
                    File.WriteAllBytes(dllPath, oldDll);
                    File.WriteAllBytes(manifestPath, oldManifest);
                    AssetDatabase.ImportAsset(ManifestAssetPath, ImportAssetOptions.ForceUpdate);
                    AssetDatabase.ImportAsset(DllAssetPath, ImportAssetOptions.ForceUpdate);
                }
                else
                {
                    AssetDatabase.DeleteAsset(DllAssetPath);
                    AssetDatabase.DeleteAsset(ManifestAssetPath);
                }
                throw;
            }
        }

        public static string ValidateLoaded()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Wait for Unity compilation/import to finish.");
            Manifest manifest = ReadAndCheck(Path.Combine(RepoRoot, AssetDirectory));
            var loaded = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "Unomata.Core").ToArray();
            if (loaded.Length != 1) throw new InvalidOperationException("Expected exactly one loaded Core assembly, got " + loaded.Length);
            if (loaded[0].ManifestModule.ModuleVersionId.ToString() != manifest.assembly.mvid)
                throw new InvalidOperationException("Loaded Core module is stale. Wait for domain reload.");
            if (loaded[0].GetType("Unomata.Core.HackSession", false) == null ||
                loaded[0].GetType("Unomata.Core.HackResult", false) == null)
                throw new InvalidOperationException("Core public API is missing.");
            var importer = AssetImporter.GetAtPath(DllAssetPath) as PluginImporter;
            if (importer == null || importer.isNativePlugin || !importer.GetCompatibleWithAnyPlatform() ||
                !importer.GetCompatibleWithEditor() || importer.GetExcludeEditorFromAnyPlatform() ||
                importer.GetEditorData("CPU") != "AnyCPU" ||
                GetImporterFlag(importer, "IsExplicitlyReferenced") || !GetImporterFlag(importer, "ValidateReferences"))
                throw new InvalidOperationException("PluginImporter settings differ from the integration contract.");
            foreach (var candidate in PluginImporter.GetAllImporters())
            {
                if (candidate.assetPath == DllAssetPath || candidate.isNativePlugin) continue;
                try
                {
                    if (AssemblyName.GetAssemblyName(candidate.assetPath).Name == "Unomata.Core")
                        throw new InvalidOperationException("Duplicate Core assembly: " + candidate.assetPath);
                }
                catch (BadImageFormatException) { continue; } // Native content with a managed extension is not Core.
            }
            return JsonUtility.ToJson(new ImportReport
            {
                status = "loaded-and-verified", guid = AssetDatabase.AssetPathToGUID(DllAssetPath),
                mvid = manifest.assembly.mvid, fingerprint = manifest.inputFingerprint,
                message = "Editor only; Player/IL2CPP not tested."
            });
        }

        public static Manifest ReadAndCheck(string directory)
        {
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(directory, "CoreBuildManifest.json")));
            if (manifest == null || manifest.schemaVersion != 1 || manifest.targetFramework != "netstandard2.1" ||
                manifest.configuration != "Release" || manifest.assembly == null ||
                manifest.assembly.name != "Unomata.Core" || manifest.assembly.targetFramework != ".NETStandard,Version=v2.1")
                throw new InvalidOperationException("Invalid Core manifest.");
            var dll = File.ReadAllBytes(Path.Combine(directory, "Unomata.Core.dll"));
            if (Sha(dll) != manifest.assembly.sha256 || dll.LongLength != manifest.assembly.sizeBytes)
                throw new InvalidOperationException("Core DLL hash/size differs from the verified manifest.");
            if (manifest.inputs == null || manifest.inputs.Length == 0) throw new InvalidOperationException("No build inputs.");
            foreach (var input in manifest.inputs)
            {
                string path = Path.GetFullPath(Path.Combine(RepoRoot, input.path));
                if (!path.StartsWith(RepoRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(path) || Sha(File.ReadAllBytes(path)) != input.sha256)
                    throw new InvalidOperationException("Core artifact is stale: " + input.path);
            }
            var recordedPaths = new System.Collections.Generic.HashSet<string>(manifest.inputs.Select(i => i.path), StringComparer.OrdinalIgnoreCase);
            foreach (string relativeDirectory in new[] { "", "CardChainCore", "CardChainCore/src", "CardChainCore/src/Unomata.Core" })
            foreach (string configName in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "global.json", "NuGet.Config", "nuget.config", ".editorconfig" })
            {
                string relative = string.IsNullOrEmpty(relativeDirectory) ? configName : relativeDirectory + "/" + configName;
                if (File.Exists(Path.Combine(RepoRoot, relative)) && !recordedPaths.Contains(relative))
                    throw new InvalidOperationException("New Core build input: " + relative);
            }
            string[] actualSources = Directory.GetFiles(Path.Combine(RepoRoot,"CardChainCore/src/Unomata.Core"),"*.cs",SearchOption.AllDirectories)
                .Where(p => !p.Replace('\\','/').Contains("/bin/") && !p.Replace('\\','/').Contains("/obj/"))
                .Select(p => p.Substring(RepoRoot.Length + 1).Replace('\\','/')).OrderBy(p => p,StringComparer.Ordinal).ToArray();
            string[] recordedSources = manifest.inputs.Where(i => i.kind == "source").Select(i => i.path).OrderBy(p => p,StringComparer.Ordinal).ToArray();
            if (actualSources.Length != manifest.sourceCount || !actualSources.SequenceEqual(recordedSources))
                throw new InvalidOperationException("Core runtime source set changed.");
            string fingerprint = Sha(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", manifest.inputs.Select(i => i.path + ":" + i.sha256))));
            if (fingerprint != manifest.inputFingerprint) throw new InvalidOperationException("Manifest input fingerprint is invalid.");
            return manifest;
        }

        private static void RunVerification(string executable, string directory)
        {
            if (string.IsNullOrEmpty(executable) || !File.Exists(executable))
                throw new ArgumentException("Pass an installed PowerShell 7.2+ executable path.", nameof(executable));
            var info = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = "-NoProfile -File " + Quote(Path.Combine(RepoRoot,"Tools/Build-CoreForUnity.ps1")) +
                    " -VerifyOnly -ArtifactDirectory " + Quote(directory),
                WorkingDirectory = RepoRoot, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var process = Process.Start(info))
            {
                if (process == null) throw new InvalidOperationException("Could not start Core verification.");
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(30000)) { process.Kill(); throw new TimeoutException("Core verification exceeded 30 seconds."); }
                if (process.ExitCode != 0) throw new InvalidOperationException("Core verification failed: " + stderr.Result + stdout.Result);
            }
        }
        private static string Quote(string path)
        {
            if (path.Contains("\"")) throw new ArgumentException("Quote in path.");
            return "\"" + path.TrimEnd('\\') + "\"";
        }
        private static string Sha(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        }
        private static PropertyInfo ImporterFlag(string name)
        {
            var property = typeof(PluginImporter).GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (property == null) throw new NotSupportedException("This Unity version lacks PluginImporter." + name);
            return property;
        }
        private static bool GetImporterFlag(PluginImporter importer, string name) => (bool)ImporterFlag(name).GetValue(importer);
        private static void SetImporterFlag(PluginImporter importer, string name, bool value) => ImporterFlag(name).SetValue(importer,value);
        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash=path.LastIndexOf('/');
            EnsureFolder(path.Substring(0,slash));
            AssetDatabase.CreateFolder(path.Substring(0,slash),path.Substring(slash+1));
        }
        [Serializable] private sealed class ImportReport { public string status, guid, mvid, fingerprint, message; }
    }
}
