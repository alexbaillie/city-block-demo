using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CityDemo.EditorTools
{
    /// <summary>
    /// Steps that tools/setup-windows.ps1 runs from the command line with -executeMethod.
    /// Each batch-mode step ends by calling EditorApplication.Exit: 0 means it worked.
    /// Every line it prints starts with "[CityDemo]" so the script can find it in the log.
    /// You never need to call these yourself; the City Demo menu does the same jobs by hand.
    /// </summary>
    public static class CityDemoAutomation
    {
        private const string Tag = "[CityDemo] ";
        private const string SettingsFolder = "Assets/Settings";
        private const string UrpAssetPath = SettingsFolder + "/CityDemo_URP.asset";
        private const string UrpRendererPath = SettingsFolder + "/CityDemo_URP_Renderer.asset";

        private static readonly string[] RequiredPackages =
        {
            "com.unity.render-pipelines.universal",
            "com.unity.inputsystem",
            "com.unity.test-framework",
        };

        private static AddAndRemoveRequest _packageRequest;

        // =====================================================================
        // Step 1 (batch mode): packages and input handling
        // =====================================================================

        /// <summary>Adds URP, the Input System and the Test Framework if they're missing.</summary>
        public static void InstallPackages()
        {
            try
            {
                EnableNewInputSystem();

                string manifest = File.ReadAllText("Packages/manifest.json");
                string[] missing = RequiredPackages.Where(p => !manifest.Contains("\"" + p + "\"")).ToArray();
                if (missing.Length == 0)
                {
                    Log("PASS packages: URP, Input System and Test Framework are already installed.");
                    EditorApplication.Exit(0);
                    return;
                }

                Log("Installing packages: " + string.Join(", ", missing));
                SessionState.SetBool(InstallingKey, true);
                _packageRequest = Client.AddAndRemove(missing, null);
                EditorApplication.update += WaitForPackages;
            }
            catch (Exception e)
            {
                Fail("packages", e);
            }
        }

        private const string InstallingKey = "CityDemo.InstallingPackages";

        /// <summary>
        /// Safety net: adding packages makes Unity reload all scripts, which throws away the
        /// WaitForPackages callback. If that happens mid-install, finish here after the reload.
        /// </summary>
        [InitializeOnLoadMethod]
        private static void FinishPackageInstallAfterReload()
        {
            if (!Application.isBatchMode || !SessionState.GetBool(InstallingKey, false)) return;
            EditorApplication.delayCall += () =>
            {
                if (_packageRequest != null) return; // the normal path is still waiting
                SessionState.EraseBool(InstallingKey);
                string manifest = File.ReadAllText("Packages/manifest.json");
                string[] missing = RequiredPackages.Where(p => !manifest.Contains("\"" + p + "\"")).ToArray();
                if (missing.Length == 0)
                {
                    Log("PASS packages: installed.");
                    EditorApplication.Exit(0);
                }
                else
                {
                    Log("FAIL packages: still missing " + string.Join(", ", missing));
                    EditorApplication.Exit(1);
                }
            };
        }

        private static void WaitForPackages()
        {
            if (_packageRequest == null || !_packageRequest.IsCompleted) return;
            EditorApplication.update -= WaitForPackages;
            SessionState.EraseBool(InstallingKey);

            if (_packageRequest.Status == StatusCode.Success)
            {
                Log("PASS packages: installed.");
                EditorApplication.Exit(0);
            }
            else
            {
                Log("FAIL packages: " + (_packageRequest.Error != null ? _packageRequest.Error.message : "unknown error"));
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Player Settings > Active Input Handling. 0 = old Input Manager only, 1 = new Input System,
        /// 2 = both. Starter Assets needs the new one; "both" is the safest choice for a fresh project.
        /// </summary>
        private static void EnableNewInputSystem()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (assets == null || assets.Length == 0) return;

            SerializedObject so = new SerializedObject(assets[0]);
            SerializedProperty prop = so.FindProperty("activeInputHandler");
            if (prop == null || prop.intValue != 0) return;

            prop.intValue = 2;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(assets[0]);
            AssetDatabase.SaveAssets();
            Log("Set Active Input Handling to 'Both' (takes effect the next time Unity starts).");
        }

        // =====================================================================
        // Step 2 (batch mode): switch the project to URP
        // =====================================================================

        public static void ConfigureUrp()
        {
            try
            {
                RenderPipelineAsset current = GraphicsSettings.defaultRenderPipeline;
                if (IsUrp(current))
                {
                    Log("PASS urp: already using " + AssetDatabase.GetAssetPath(current));
                    EditorApplication.Exit(0);
                    return;
                }

                Type rendererDataType = FindType("UnityEngine.Rendering.Universal.UniversalRendererData");
                Type assetType = FindType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset");
                if (rendererDataType == null || assetType == null)
                {
                    Log("FAIL urp: the Universal RP package isn't installed (or hasn't compiled yet).");
                    EditorApplication.Exit(1);
                    return;
                }

                RenderPipelineAsset asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(UrpAssetPath);
                if (asset == null)
                {
                    EnsureFolder(SettingsFolder);
                    ScriptableObject rendererData = ScriptableObject.CreateInstance(rendererDataType);
                    AssetDatabase.CreateAsset(rendererData, UrpRendererPath);

                    MethodInfo create = assetType.GetMethods(BindingFlags.Public | BindingFlags.Static)
                        .First(m => m.Name == "Create" && m.GetParameters().Length == 1);
                    asset = (RenderPipelineAsset)create.Invoke(null, new object[] { rendererData });
                    AssetDatabase.CreateAsset(asset, UrpAssetPath);
                }

                GraphicsSettings.defaultRenderPipeline = asset;

                // Quality levels can override the pipeline; point them all at the same asset.
                int currentLevel = QualitySettings.GetQualityLevel();
                for (int i = 0; i < QualitySettings.names.Length; i++)
                {
                    QualitySettings.SetQualityLevel(i, false);
                    QualitySettings.renderPipeline = asset;
                }
                QualitySettings.SetQualityLevel(currentLevel, false);

                AssetDatabase.SaveAssets();
                Log("PASS urp: project now uses " + UrpAssetPath);
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Fail("urp", e);
            }
        }

        // =====================================================================
        // Step 3 (GUI): help with importing Starter Assets
        // =====================================================================

        /// <summary>Opens the Package Manager and shows the import steps. Run without -batchmode.</summary>
        public static void OpenForStarterAssets()
        {
            EditorApplication.delayCall += () =>
            {
                UnityEditor.PackageManager.UI.Window.Open("");
                EditorUtility.DisplayDialog("City Demo setup: import Starter Assets",
                    "1. In the Package Manager window, click 'My Assets' on the left (sign in if asked).\n" +
                    "2. Select 'Starter Assets - ThirdPerson' and click Download, then Import.\n" +
                    "3. In the import window, leave everything ticked and click Import.\n" +
                    "4. If asked to install dependencies or enable the new input system, click Yes / Install.\n" +
                    "5. Wait for the progress bar (bottom right) to finish, then close Unity.\n\n" +
                    "The setup script carries on by itself once Unity is closed.", "OK");
            };
        }

        // =====================================================================
        // Step 4 (batch mode): build the scene and check it
        // =====================================================================

        public static void BuildAndCheck()
        {
            List<string> problems = new List<string>();
            try
            {
                if (!AssetDatabase.IsValidFolder("Assets/StarterAssets"))
                {
                    problems.Add("Assets/StarterAssets is missing: Starter Assets hasn't been imported.");
                }

                bool urp = IsUrp(GraphicsSettings.currentRenderPipeline);
                if (!urp) problems.Add("The project isn't using URP, so materials would look pink.");

                if (urp)
                {
                    int upgraded = UpgradeBuiltInMaterials("Assets/StarterAssets");
                    if (upgraded > 0) Log("Converted " + upgraded + " Starter Assets materials to URP/Lit.");
                }

                string playerReport = CityBlockBuilder.BuildDemoSceneUnattended();
                Log("Scene: " + playerReport);
                CheckScene(problems, urp);
            }
            catch (Exception e)
            {
                problems.Add(e.ToString());
            }

            foreach (string p in problems) Log("FAIL build: " + p);
            if (problems.Count == 0) Log("PASS build: " + CityBlockBuilder.ScenePath + " built and checked.");
            EditorApplication.Exit(problems.Count == 0 ? 0 : 1);
        }

        private static void CheckScene(List<string> problems, bool urp)
        {
            if (GameObject.Find("CityBlock") == null) problems.Add("No CityBlock object in the scene.");
            if (GameObject.Find("PlayerSpawn") == null) problems.Add("No PlayerSpawn object in the scene.");

            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player == null)
            {
                problems.Add("No player (object tagged 'Player') in the scene.");
            }
            else
            {
                if (player.GetComponent<CharacterController>() == null) problems.Add("The player has no CharacterController.");
                if (player.GetComponent("ThirdPersonController") == null) problems.Add("The player has no ThirdPersonController.");
                if (player.GetComponent("PlayerInput") == null) problems.Add("The player has no PlayerInput (Input System).");
            }

            GameObject[] mainCameras = GameObject.FindGameObjectsWithTag("MainCamera");
            if (mainCameras.Length != 1)
            {
                problems.Add("Expected exactly one camera tagged MainCamera, found " + mainCameras.Length + ".");
            }
            else if (mainCameras[0].GetComponent("CinemachineBrain") == null)
            {
                problems.Add("The main camera has no CinemachineBrain, so it won't follow the player.");
            }

            if (urp)
            {
                HashSet<string> bad = new HashSet<string>();
                foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    foreach (Material m in r.sharedMaterials)
                    {
                        if (m == null || m.shader == null) continue;
                        if (IsBuiltInOnlyShader(m.shader.name)) bad.Add(m.name + " (" + m.shader.name + ")");
                    }
                }
                if (bad.Count > 0) problems.Add("These materials will look pink in URP: " + string.Join(", ", bad));
            }
        }

        /// <summary>
        /// Switches built-in "Standard" materials to URP/Lit, keeping colour, textures and smoothness.
        /// Starter Assets ships with built-in materials, which render pink in URP.
        /// </summary>
        private static int UpgradeBuiltInMaterials(string folder)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) return 0;

            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null || m.shader == null || !IsBuiltInOnlyShader(m.shader.name)) continue;

                Color colour = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                Texture mainTex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                Vector2 scale = m.HasProperty("_MainTex") ? m.GetTextureScale("_MainTex") : Vector2.one;
                Vector2 offset = m.HasProperty("_MainTex") ? m.GetTextureOffset("_MainTex") : Vector2.zero;
                Texture normal = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
                Texture metallicMap = m.HasProperty("_MetallicGlossMap") ? m.GetTexture("_MetallicGlossMap") : null;
                float smoothness = m.HasProperty("_Glossiness") ? m.GetFloat("_Glossiness") : 0.5f;
                float metallic = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
                bool emissive = m.IsKeywordEnabled("_EMISSION");
                Color emission = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
                Texture emissionMap = m.HasProperty("_EmissionMap") ? m.GetTexture("_EmissionMap") : null;

                m.shader = lit;
                m.SetColor("_BaseColor", colour);
                m.SetTexture("_BaseMap", mainTex);
                m.SetTextureScale("_BaseMap", scale);
                m.SetTextureOffset("_BaseMap", offset);
                m.SetFloat("_Smoothness", smoothness);
                m.SetFloat("_Metallic", metallic);
                if (normal != null)
                {
                    m.SetTexture("_BumpMap", normal);
                    m.EnableKeyword("_NORMALMAP");
                }
                if (metallicMap != null)
                {
                    m.SetTexture("_MetallicGlossMap", metallicMap);
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                if (emissive)
                {
                    m.SetColor("_EmissionColor", emission);
                    if (emissionMap != null) m.SetTexture("_EmissionMap", emissionMap);
                    m.EnableKeyword("_EMISSION");
                }

                EditorUtility.SetDirty(m);
                count++;
            }

            if (count > 0) AssetDatabase.SaveAssets();
            return count;
        }

        private static bool IsBuiltInOnlyShader(string shaderName)
        {
            return shaderName == "Standard" ||
                   shaderName == "Standard (Specular setup)" ||
                   shaderName == "Autodesk Interactive" ||
                   shaderName == "Hidden/InternalErrorShader" ||
                   shaderName.StartsWith("Legacy Shaders/", StringComparison.Ordinal);
        }

        // =====================================================================
        // Step 6 (GUI): open the scene and press Play for the user
        // =====================================================================

        public static void OpenSceneAndPlay()
        {
            EditorApplication.delayCall += () =>
            {
                if (!File.Exists(CityBlockBuilder.ScenePath))
                {
                    EditorUtility.DisplayDialog("City Demo", CityBlockBuilder.ScenePath +
                        " doesn't exist yet. Use City Demo > Build Demo Scene (one click) first.", "OK");
                    return;
                }
                EditorSceneManager.OpenScene(CityBlockBuilder.ScenePath, OpenSceneMode.Single);
                EditorApplication.isPlaying = true;
            };
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private static bool IsUrp(RenderPipelineAsset asset)
        {
            return asset != null && asset.GetType().FullName == "UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset";
        }

        private static void Log(string message)
        {
            Debug.Log(Tag + message);
        }

        private static void Fail(string step, Exception e)
        {
            Log("FAIL " + step + ": " + e);
            EditorApplication.Exit(1);
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName);
                if (type != null) return type;
            }
            return null;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
