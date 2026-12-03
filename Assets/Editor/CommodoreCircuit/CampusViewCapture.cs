using System.IO;
using UnityEditor;
using UnityEngine;

namespace CommodoreCircuit.EditorTools
{
    /// <summary>
    /// CommodoreCircuit > Debug > Capture Campus Track Views
    /// Renders a few rider-height views around the campus track plus two aerial views to PNG files
    /// in .utmp/views (git-ignored), for checking how the scenery looks without driving the lap.
    /// </summary>
    public static class CampusViewCapture
    {
        private struct Pose
        {
            public Vector3 eye, target; public float fov;
            public Pose(float ex, float ey, float ez, float tx, float ty, float tz, float f) { eye = new Vector3(ex, ey, ez); target = new Vector3(tx, ty, tz); fov = f; }
        }

        private static readonly Pose[] Poses =
        {
            new Pose(260f, 230f, 160f, -110f, 0f, -110f, 55f),
            new Pose(-330f, 160f, -380f, -90f, 0f, -90f, 55f),
            new Pose(-4.0f,1.7f,6.4f,-13.5f,1.4f,21.6f,70f),
            new Pose(-91.2f,1.7f,-30.0f,-105.6f,1.4f,-38.1f,70f),
            new Pose(-188.2f,1.7f,-81.7f,-198.3f,1.4f,-95.2f,70f),
            new Pose(-196.6f,1.7f,-205.5f,-188.8f,1.4f,-221.7f,70f),
            new Pose(-93.7f,1.7f,-238.3f,-82.9f,1.4f,-223.9f,70f),
            new Pose(15.9f,1.7f,-173.0f,30.8f,1.4f,-163.3f,70f),
            new Pose(23.2f,1.7f,-71.3f,27.8f,1.4f,-54.0f,70f),
        };

        [MenuItem("CommodoreCircuit/Debug/Capture Campus Track Views")]
        private static void Capture()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../.utmp/views"));
            Directory.CreateDirectory(dir);
            var go = new GameObject("__CaptureCam") { hideFlags = HideFlags.HideAndDontSave };
            Camera cam = go.AddComponent<Camera>();
            cam.farClipPlane = 2000f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var rt = new RenderTexture(1280, 720, 24);
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                for (int i = 0; i < Poses.Length; i++)
                {
                    cam.transform.position = Poses[i].eye;
                    cam.transform.LookAt(Poses[i].target);
                    cam.fieldOfView = Poses[i].fov;
                    cam.targetTexture = rt;
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(dir, $"view{i}.png"), tex.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(go);
            }
            Debug.Log("Campus views saved to " + dir);
        }
    }
}
