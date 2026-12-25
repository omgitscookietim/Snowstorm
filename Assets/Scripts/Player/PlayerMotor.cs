using UnityEngine;

namespace Player
{
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [SerializeField] private float speed = 7f;
        private CharacterController controller;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
        }

        public void Move(Vector2 input)
        {
            Vector3 horizontalMovement = new Vector3(input.x, 0f, input.y);
            horizontalMovement = Vector3.ClampMagnitude(horizontalMovement, 1f);
            controller.Move(horizontalMovement * (Time.deltaTime * speed));
        }
    }
}
