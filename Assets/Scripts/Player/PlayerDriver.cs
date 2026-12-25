using UnityEngine;
using UnityEngine.InputSystem; 

namespace Player
{
    //comment
    
    [RequireComponent(typeof(PlayerMotor))]
    public class PlayerDriver:MonoBehaviour
    {
        [SerializeField] private InputActionReference moveAction;
        private PlayerMotor playerMotor;
        
        private void Awake()
        {
            playerMotor = GetComponent<PlayerMotor>();
        }

        private void OnEnable()
        {
            moveAction.action.Enable();
        }

        private void OnDisable()
        {
            moveAction.action.Disable();
        }
        
        private void Update()
        {
            playerMotor.Move(moveAction.action.ReadValue<Vector2>());
        }
    }
}
