using UnityEngine;

namespace Player
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [SerializeField] private float speed = 7f;
        [SerializeField] private float gravity = -24f;
        [SerializeField] private float horizontalAcceleration = 77f;
        [SerializeField] private float horizontalDeceleration = 42f;
        [SerializeField] private float jumpHeight = 1.4f;
        
        private float verticalVelocity;
        private Vector3 horizontalVelocity;
        
        private CharacterController controller;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
        }

        public void Move(Vector3 input)
        {
            UpdateHorizontalVelocity(input);
            UpdateVerticalVelocity();

            // Combine both velocities to determine the player's movement.
            Vector3 finalVelocity = horizontalVelocity + (Vector3.up * verticalVelocity);

            // Move the player by the distance traveled this frame.
            controller.Move(finalVelocity * Time.deltaTime);
        }
        
        private void UpdateHorizontalVelocity(Vector3 input)
        {
            // Prevent the player from moving faster diagonally with a clamp and calculate velocity.
            Vector3 targetVelocity = Vector3.ClampMagnitude(input, 1f) * speed; 
            

            // If the player is inputting
            if (input.sqrMagnitude > 0f)
            {
                // move them towards their target velocity
                horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetVelocity, horizontalAcceleration * Time.deltaTime);
            }
            else
            {
                // move them towards 0 velocity
                horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, Vector3.zero, horizontalDeceleration * Time.deltaTime);
            }
        }
        
        private void UpdateVerticalVelocity()
        {
            // If the player is grounded and moving downward...
            if (controller.isGrounded && verticalVelocity < 0f)
            {
                // Maintain a bit of velocity to force the player down
                verticalVelocity = -2f;
            }
            // Otherwise, the player is airborne or moving upward...
            else
            {
                // Calculate how much gravity changes the player's vertical velocity this frame
                verticalVelocity += gravity * Time.deltaTime;
            }
        }

        public void Jump()
        {
            // If the player is grounded...
            if (controller.isGrounded)
            {
                // Set the player's upward velocity to reach their desired jump height.
                verticalVelocity = Mathf.Sqrt(2f * Mathf.Abs(gravity) * jumpHeight);
            }
        }
    }
}
