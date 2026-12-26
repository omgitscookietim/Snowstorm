using UnityEngine;

namespace Player
{
    public class PlayerFacing : MonoBehaviour
    {
        [SerializeField] private Transform body;

        public void Face(float yaw)
        {
            // Rotate the player's body horizontally
            // to match their viewing direction.
            body.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }
}
