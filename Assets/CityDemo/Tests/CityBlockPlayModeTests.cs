using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace CityDemo.Tests
{
    /// <summary>
    /// Play-mode smoke test for the demo scene: loads it, checks the player stands on the street,
    /// walks forward for a moment and respawns. Run by tools/setup-windows.ps1, or by hand in
    /// Window > General > Test Runner > PlayMode. Starter Assets and the City Demo scripts are
    /// looked up by name, so this test doesn't need references to their assemblies.
    /// </summary>
    public class CityBlockPlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/CityBlock.unity";

        [UnityTest]
        public IEnumerator PlayerStandsWalksAndRespawns()
        {
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            yield return SceneManager.LoadSceneAsync("CityBlock");
#endif
            // Let physics settle and the character land on the sidewalk.
            yield return new WaitForSeconds(2f);

            GameObject spawn = GameObject.Find("PlayerSpawn");
            Assert.IsNotNull(spawn, "PlayerSpawn is missing from the scene.");
            Assert.IsNotNull(GameObject.Find("CityBlock"), "CityBlock is missing from the scene.");
            Assert.IsNotNull(GameObject.Find("DemoHUD"), "DemoHUD (the F1 panel) is missing from the scene.");
            Assert.IsNotNull(Camera.main, "There's no main camera.");

            GameObject player = GameObject.FindGameObjectWithTag("Player");
            Assert.IsNotNull(player, "There's no player (object tagged 'Player').");
            Vector3 start = player.transform.position;
            Assert.Less(Mathf.Abs(start.y - spawn.transform.position.y), 1f,
                "The player isn't standing at street level after 2 seconds (y = " + start.y + "). Did it fall through?");

            Component controller = player.GetComponent("ThirdPersonController");
            Assert.IsNotNull(controller, "The player has no ThirdPersonController.");
            object grounded = GetMember(controller, "Grounded");
            if (grounded is bool) Assert.IsTrue((bool)grounded, "The ThirdPersonController says the player isn't grounded.");

            // Walk forward for 1.5 seconds by feeding the Starter Assets input component directly,
            // the same thing the keyboard / gamepad bindings do.
            Component inputs = player.GetComponent("StarterAssetsInputs");
            Assert.IsNotNull(inputs, "The player has no StarterAssetsInputs.");
            Assert.IsTrue(SetMember(inputs, "move", new Vector2(0f, 1f)), "Couldn't set StarterAssetsInputs.move.");
            yield return new WaitForSeconds(1.5f);
            SetMember(inputs, "move", Vector2.zero);

            Vector3 moved = player.transform.position - start;
            moved.y = 0f;
            Assert.Greater(moved.magnitude, 1f, "The player didn't walk (moved " + moved.magnitude.ToString("0.00") + " m in 1.5 s).");

            // Respawn puts the player back at the start.
            spawn.SendMessage("Respawn");
            yield return null;
            yield return null;
            Vector3 offset = player.transform.position - spawn.transform.position;
            offset.y = 0f;
            Assert.Less(offset.magnitude, 0.5f, "Respawn didn't put the player back at PlayerSpawn.");

            Debug.Log("[CityDemo] PASS play: walked " + moved.magnitude.ToString("0.0") + " m and respawned. Controllers Unity can see: " + DescribeGamepads());
        }

        private static string DescribeGamepads()
        {
            System.Type gamepad = System.Type.GetType("UnityEngine.InputSystem.Gamepad, Unity.InputSystem");
            if (gamepad == null) return "unknown (Input System not found)";
            PropertyInfo all = gamepad.GetProperty("all", BindingFlags.Public | BindingFlags.Static);
            IEnumerable pads = all != null ? all.GetValue(null) as IEnumerable : null;
            if (pads == null) return "unknown";

            List<string> names = new List<string>();
            foreach (object pad in pads)
            {
                PropertyInfo displayName = pad.GetType().GetProperty("displayName");
                names.Add(displayName != null ? (string)displayName.GetValue(pad) : pad.ToString());
            }
            return names.Count == 0 ? "none" : string.Join(", ", names);
        }

        private static object GetMember(object target, string name)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            FieldInfo field = target.GetType().GetField(name, flags);
            if (field != null) return field.GetValue(target);
            PropertyInfo prop = target.GetType().GetProperty(name, flags);
            return prop != null ? prop.GetValue(target) : null;
        }

        private static bool SetMember(object target, string name, object value)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            FieldInfo field = target.GetType().GetField(name, flags);
            if (field != null)
            {
                field.SetValue(target, value);
                return true;
            }
            PropertyInfo prop = target.GetType().GetProperty(name, flags);
            if (prop != null && prop.CanWrite)
            {
                prop.SetValue(target, value);
                return true;
            }
            return false;
        }
    }
}
