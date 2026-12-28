using System;
using System.IO;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Snowstorm.Pursuit.Editor
{
    // This runs only when the user clicks Create. No code runs on asset import.
    public sealed class FirstPursuitSetup : EditorWindow
    {
        private const string Folder = "Assets/Snowstorm/FirstPursuit";
        private const string SubSceneName = "FirstPursuit";
        private const int EnemyLayer = 0; // Default, visible to the normal camera.
        private const int GroundLayer = 2; // Ignore Raycast, used only on the invisible ECS proxy.

        private CharacterController player;
        private Collider ground;
        private Vector2 offset = new Vector2(0f, 8f);

        [MenuItem("Tools/Snowstorm/Set Up First Pursuit")]
        private static void Open()
        {
            GetWindow<FirstPursuitSetup>("First Pursuit").minSize = new Vector2(355f, 255f);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Experiment 2   /   First pursuit", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Active scene", SceneManager.GetActiveScene().name);
            EditorGUILayout.Space();
            player = (CharacterController)EditorGUILayout.ObjectField(
                "Player", player, typeof(CharacterController), true);
            ground = (Collider)EditorGUILayout.ObjectField("Ground", ground, typeof(Collider), true);
            offset = EditorGUILayout.Vector2Field("Spawn offset in world X, Z (metres)", offset);
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                "Use the Player root and a flat, axis-aligned Ground. This adds a target bridge " +
                "and an auto-loading SubScene. Save the main scene after inspecting the result.",
                MessageType.Info);

            string reason = CheckSetup();
            if (reason != null)
                EditorGUILayout.HelpBox(reason, MessageType.Warning);

            using (new EditorGUI.DisabledScope(reason != null))
            {
                if (GUILayout.Button("Create first pursuer", GUILayout.Height(30f)))
                {
                    try { CreatePursuit(); }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex);
                        EditorUtility.DisplayDialog("First pursuit", ex.Message, "OK");
                    }
                }
            }
        }

        private string CheckSetup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return "Exit Play Mode first.";

            Scene main = SceneManager.GetActiveScene();
            if (!main.IsValid() || !main.isLoaded || main.isSubScene ||
                string.IsNullOrEmpty(main.path) || PrefabStageUtility.GetCurrentPrefabStage() != null)
                return "Open and save Playground as the active main scene.";

            if (player == null || ground == null)
                return "Drag the two existing objects from the Hierarchy.";
            if (player.gameObject.scene != main || ground.gameObject.scene != main)
                return "Choose both objects from the active main scene.";
            if (!player.enabled || !player.gameObject.activeInHierarchy ||
                !ground.enabled || !ground.gameObject.activeInHierarchy || ground.isTrigger)
                return "Both colliders must be active, enabled and solid.";
            if (!(ground is BoxCollider) && !(ground is MeshCollider))
                return "Choose a flat box or a rectangular plane with a Mesh Collider.";
            if (ground.attachedRigidbody != null)
                return "Use a stationary floor without a Rigidbody.";
            if (Quaternion.Angle(ground.transform.rotation, Quaternion.identity) > 0.01f)
                return "Use a floor whose world rotation is zero. The proxy matches its axis-aligned bounds.";
            if (ground is MeshCollider mesh && (mesh.sharedMesh == null || ground.bounds.size.y > 0.01f))
                return "For a Mesh Collider, use a flat, rectangular plane.";
            if (!AssetDatabase.IsValidFolder(Folder))
                return "Keep the supplied folder at " + Folder + ".";

            foreach (GameObject root in main.GetRootGameObjects())
            {
                if (root.GetComponentInChildren<PlayerTargetBridge>(true) != null)
                    return "A target bridge already exists. Use Check First Pursuit in Play Mode.";
                if (root.name == SubSceneName)
                    return "A FirstPursuit object already exists in this scene.";
            }

            Bounds bounds = ground.bounds;
            Vector3 start = player.transform.position;
            Vector3 spawn = start + new Vector3(offset.x, 0f, offset.y);
            if (!Fits(bounds, start) || !Fits(bounds, spawn))
                return "Keep the player and spawn at least 0.6 m inside the floor. Try a smaller offset.";
            if (offset.magnitude < 2f)
                return "Start at least 2 m from the player to see the chase.";
            return null;
        }

        private static bool Fits(Bounds b, Vector3 point)
        {
            return point.x >= b.min.x + 0.6f && point.x <= b.max.x - 0.6f &&
                   point.z >= b.min.z + 0.6f && point.z <= b.max.z - 0.6f;
        }

        private void CreatePursuit()
        {
            Scene main = SceneManager.GetActiveScene();
            Bounds bounds = ground.bounds;
            Vector3 p = player.transform.position;
            Vector3 spawn = new Vector3(p.x + offset.x, bounds.max.y + 1.5f, p.z + offset.y);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("URP/Lit was not found. Check your URP installation.");

            // Give every run a fresh folder. Existing assets are never overwritten.
            string output = AssetDatabase.GenerateUniqueAssetPath(Folder + "/Generated");
            string guid = AssetDatabase.CreateFolder(Folder, Path.GetFileName(output));
            output = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(output))
                throw new IOException("Could not create a folder for the new assets.");

            var red = new Material(shader) { name = "Ember" };
            red.SetColor("_BaseColor", new Color(1f, 0.14f, 0.025f, 1f));
            AssetDatabase.CreateAsset(red, output + "/Ember.mat");

            // Zero friction on both shapes keeps a flat-floor speed test repeatable.
            var slide = new PhysicsMaterial("PursuitSlide")
            {
                dynamicFriction = 0f, staticFriction = 0f, bounciness = 0f
            };
            AssetDatabase.CreateAsset(slide, output + "/PursuitSlide.asset");
            if (!AssetDatabase.Contains(red) || !AssetDatabase.Contains(slide))
                throw new IOException("Could not save the two materials. Check the Console.");

            
            string path = output + "/" + SubSceneName + ".unity";

            Scene stage = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Additive
            );

            try
            {
                if (!stage.IsValid() || !stage.isLoaded)
                    throw new InvalidOperationException(
                        "Could not load the temporary scene.");

                // Create the ECS ground proxy.
                var floor = new GameObject("PursuitGround");
                SceneManager.MoveGameObjectToScene(floor, stage);

                floor.transform.position = new Vector3(
                    bounds.center.x,
                    bounds.max.y - 0.5f,
                    bounds.center.z
                );

                var box = floor.AddComponent<BoxCollider>();
                box.size = new Vector3(bounds.size.x, 1f, bounds.size.z);

                ConfigureContact(box, GroundLayer, EnemyLayer, slide);

                // Create the enemy.
                var enemy = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                SceneManager.MoveGameObjectToScene(enemy, stage);

                enemy.name = "Pursuer";
                enemy.transform.position = spawn;
                enemy.GetComponent<MeshRenderer>().sharedMaterial = red;

                ConfigureContact(
                    enemy.GetComponent<SphereCollider>(),
                    EnemyLayer,
                    GroundLayer,
                    slide
                );

                var rb = enemy.AddComponent<Rigidbody>();
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.linearDamping = 0f;

                enemy.AddComponent<PursuerAuthoring>();

                // Verify ownership and save the generated scene.
                if (floor.scene != stage ||
                    enemy.scene != stage ||
                    !EditorSceneManager.SaveScene(stage, path))
                {
                    throw new IOException(
                        "Could not save the generated pursuit scene.");
                }
            }
            finally
            {
                if (main.IsValid() && main.isLoaded &&
                    SceneManager.GetActiveScene() != main)
                {
                    SceneManager.SetActiveScene(main);
                }

                if (stage.IsValid() && stage.isLoaded)
                    EditorSceneManager.CloseScene(stage, true);
            }


            SceneAsset asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            if (asset == null)
                throw new IOException("Could not reload " + path + ". Check the generated folder.");

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create first pursuit");
            var holder = new GameObject(SubSceneName);
            holder.SetActive(false);
            var sub = holder.AddComponent<SubScene>();
            sub.SceneAsset = asset;
            sub.AutoLoadScene = true;
            holder.SetActive(true);
            Undo.RegisterCreatedObjectUndo(holder, "Add pursuit SubScene");
            Undo.AddComponent<PlayerTargetBridge>(player.gameObject);
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(main);
            Selection.activeGameObject = holder;
            Debug.Log("First pursuit created. Save the main scene. New assets in " + output, holder);
        }

        private static void ConfigureContact(Collider shape, int layer, int other, PhysicsMaterial material)
        {
            // The two baked shapes accept only each other's layer. No project-wide changes.
            shape.gameObject.layer = layer;
            shape.includeLayers = 1 << other;
            shape.excludeLayers = ~(1 << other);
            shape.sharedMaterial = material;
        }
    }
}
