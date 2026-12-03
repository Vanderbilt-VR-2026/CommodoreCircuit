using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    public static class InteractableUtil
    {
        /// <summary>Depth-first search for a descendant by exact name.</summary>
        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var hit = FindDeep(child, name);
                if (hit != null) return hit;
            }
            return null;
        }

        /// <summary>
        /// A look-only copy of a prefab: no scripts, colliders or rigidbodies, so it can't
        /// trigger anything. Built while inactive so none of the prefab's scripts ever run.
        /// </summary>
        public static GameObject MakeDisplayCopy(GameObject prefab, Transform parent)
        {
            if (prefab == null) return null;
            var holder = new GameObject("DisplayCopyHolder");
            holder.SetActive(false);
            var copy = Object.Instantiate(prefab, holder.transform);
            foreach (var mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            foreach (var c in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var rb in copy.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            foreach (var tr in copy.GetComponentsInChildren<TrailRenderer>(true)) Object.DestroyImmediate(tr);
            copy.transform.SetParent(parent, false);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            Object.Destroy(holder);
            return copy;
        }

        /// <summary>Scales <paramref name="go"/> so its biggest side is <paramref name="size"/> metres and centres it on its parent.</summary>
        public static void FitTo(GameObject go, float size)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            float biggest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (biggest < 1e-4f) return;
            float s = size / biggest;
            go.transform.localScale *= s;
            Vector3 centreOffset = go.transform.position - b.center;
            go.transform.position += centreOffset * s;
        }

        /// <summary>Remembers a part's rest pose so animation layers on top of it.</summary>
        public struct Rest
        {
            public Transform t;
            public Vector3 pos;
            public Quaternion rot;

            public Rest(Transform t)
            {
                this.t = t;
                pos = t != null ? t.localPosition : Vector3.zero;
                rot = t != null ? t.localRotation : Quaternion.identity;
            }

            /// <summary>Apply an offset in the PARENT's space (axes match the model root).</summary>
            public void Pose(Vector3 eulerOffset, Vector3 posOffset = default)
            {
                if (t == null) return;
                t.localRotation = Quaternion.Euler(eulerOffset) * rot;
                t.localPosition = pos + posOffset;
            }
        }
    }
}
