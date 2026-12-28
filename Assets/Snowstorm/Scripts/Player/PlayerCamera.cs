using UnityEngine;

namespace Player
{
    public class PlayerCamera : MonoBehaviour
    {
        [SerializeField] private Transform cameraTarget;
        [SerializeField] private float sensitivity = 0.15f;

        private float yaw;
        private float pitch;

        public float Yaw => yaw;

        private void Awake()
        {
            yaw = cameraTarget.localEulerAngles.y;
            pitch = cameraTarget.localEulerAngles.x;
        }

        public void Look(Vector2 input)
        {
            // Update the player's horizontal viewing direction.
            yaw += input.x * sensitivity;
            
            // Update the player's vertical viewing direction.
            pitch -= input.y * sensitivity;
            
            // Prevent the player from looking too far up or down.
            pitch = Mathf.Clamp(pitch, -70f, 70f);
            
            // Apply the viewing direction to the camera target.
            cameraTarget.localRotation = Quaternion.Euler(pitch, yaw, 0f);
        }
        
        public Vector3 GetMovementDirection(Vector2 input)
        {
            // Get the camera's forward direction.
            Vector3 forward = cameraTarget.forward;

            // Remove vertical movement and restore the vector's length.
            forward.y = 0f;
            forward.Normalize();

            // Get the camera's right direction.
            Vector3 right = cameraTarget.right;

            // Combine forward and sideways movement based on player input.
            Vector3 movementVector = forward * input.y + right * input.x;

            // Return the resulting movement vector.
            return movementVector;
        }
    }
}