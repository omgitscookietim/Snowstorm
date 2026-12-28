using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Snowstorm.Splash.Editor
{
    public static class SplashChecks
    {
        [MenuItem("Tools/Snowstorm/Check Splash")]
        public static void Check()
        {
            if (CheckLaunch() && CheckBurst())
                Debug.Log("Splash math passed. Fire in Play Mode to verify baking, collision events and recovery.");
            else
                Debug.LogError("Splash math failed. Check the launch and burst functions before testing in Play Mode.");
        }

        private static bool CheckLaunch()
        {
            float3 v = SplashMath.Loft(new float3(0f, 0f, 17f), 18f);
            float pitch = math.degrees(math.atan2(v.y, v.z));
            return math.abs(pitch - 18f) < 0.001f && math.abs(math.length(v) - 17f) < 0.001f &&
                math.all(SplashMath.Loft(float3.zero, 18f) == float3.zero);
        }

        private static bool CheckBurst()
        {
            var s = new SplashSettings { Height = 5f, Radius = 6.5f, Spread = 7f };
            const float g = 9.81f;
            float3 middle = new float3(0f, -3f, 0f);
            if (!SplashMath.LaunchEnemy(in s, float3.zero, g, ref middle, out float time))
                return false;
            if (math.abs(middle.y * middle.y / (2f * g) - 5f) > 0.001f || time < 2f)
                return false;
            float3 right = float3.zero;
            float3 left = float3.zero;
            float3 offset = new float3(2.5f, 0f, 0f);
            if (!SplashMath.LaunchEnemy(in s, offset, g, ref right, out _) ||
                !SplashMath.LaunchEnemy(in s, -offset, g, ref left, out _))
                return false;
            if (!(right.x > 0f && left.x < 0f && right.y > 0f && right.y < middle.y))
                return false;
            float3 far = new float3(1f, 2f, 3f);
            return !SplashMath.LaunchEnemy(in s, new float3(0f, 0f, s.Radius), g, ref far, out _) &&
                math.all(far == new float3(1f, 2f, 3f));
        }
    }
}
