using UnityEngine;
using UnityEngine.InputSystem; 

namespace Player
{
    
    [RequireComponent(typeof(PlayerMotor))]
    [RequireComponent(typeof(PlayerCamera))]
    [RequireComponent(typeof(PlayerFacing))]
    
    public class PlayerDriver:MonoBehaviour
    {
        [SerializeField] private InputActionReference moveAction;
        [SerializeField] private InputActionReference jumpAction;
        [SerializeField] private InputActionReference lookAction;
        
        private PlayerMotor playerMotor;
        private PlayerCamera playerCamera;
        private PlayerFacing playerFacing;
        
        private void Awake()
        {
            playerMotor = GetComponent<PlayerMotor>();
            playerCamera = GetComponent<PlayerCamera>();
            playerFacing = GetComponent<PlayerFacing>();
        }

        private void OnEnable()
        {
            moveAction.action.Enable();
            jumpAction.action.Enable();
            lookAction.action.Enable();
            
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void OnDisable()
        {
            moveAction.action.Disable();
            jumpAction.action.Disable();
            lookAction.action.Disable();

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        
        private void Update()
        {
            // Read mouse input and update the player's viewing direction.
            playerCamera.Look(lookAction.action.ReadValue<Vector2>());

            // Rotate the player's body to match their viewing direction.
            playerFacing.Face(playerCamera.Yaw);

            // Read the player's movement input.
            Vector2 playerMovement = moveAction.action.ReadValue<Vector2>();

            // Convert movement input into a camera-relative movement vector.
            Vector3 relativeMovementVector = playerCamera.GetMovementDirection(playerMovement);

            // If the player requests a jump...
            if (jumpAction.action.WasPressedThisFrame())
            {
                playerMotor.Jump();
            }

            // Move the player using the camera-relative movement vector.
            playerMotor.Move(relativeMovementVector);
        }
    }
}
