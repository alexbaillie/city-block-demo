using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CityDemo
{
    /// <summary>
    /// Sits on the PlayerSpawn object. Puts the player back here if they fall out of the
    /// world, or when you press R (keyboard) / Back (Xbox controller).
    /// </summary>
    public class PlayerSafetyNet : MonoBehaviour
    {
        [Tooltip("If the player drops below this height they are respawned.")]
        [SerializeField] private float killHeight = -10f;

        private Transform _player;
        private float _nextSearchTime;

        private void Update()
        {
            if (_player == null)
            {
                if (Time.unscaledTime < _nextSearchTime) return;
                _nextSearchTime = Time.unscaledTime + 1f;
                GameObject found = GameObject.FindGameObjectWithTag("Player");
                if (found == null) return;
                _player = found.transform;
            }

            if (_player.position.y < killHeight || RespawnPressed())
            {
                Respawn();
            }
        }

        private static bool RespawnPressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame) return true;
            Gamepad gamepad = Gamepad.current;
            if (gamepad != null && gamepad.selectButton.wasPressedThisFrame) return true;
            return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.R);
#else
            return false;
#endif
        }

        public void Respawn()
        {
            if (_player == null) return;

            // A CharacterController overrides position changes while it is enabled,
            // so switch it off for the teleport.
            CharacterController controller = _player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            _player.SetPositionAndRotation(transform.position, transform.rotation);
            if (controller != null) controller.enabled = true;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.8f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.5f);
            Gizmos.DrawLine(transform.position + Vector3.up * 0.9f,
                            transform.position + Vector3.up * 0.9f + transform.forward * 1.5f);
        }
    }
}
