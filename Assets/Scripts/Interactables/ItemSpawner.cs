using UnityEngine;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// Spawns a used item into the world. The player who used it calls this with
    /// owner = true; every other client calls it with owner = false when the
    /// NetworkRacer RPC arrives, so everyone sees the same cannonball or textbook.
    /// Only the owner's cannonball deals hits; traps hit whoever drives into them on
    /// their own headset.
    /// </summary>
    public static class ItemSpawner
    {
        public static void Spawn(ItemType type, Vector3 position, Vector3 direction, bool owner, IRacerEffects user = null)
        {
            var catalog = ItemCatalog.Instance;
            if (catalog == null) return;

            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f) direction = Vector3.forward;
            direction.Normalize();
            Quaternion facing = Quaternion.LookRotation(direction, Vector3.up);

            switch (type)
            {
                case ItemType.Cannon:
                case ItemType.Frisbee:
                    var prefab = type == ItemType.Cannon ? catalog.cannonball : catalog.frisbee;
                    if (prefab == null) return;
                    var thrown = Object.Instantiate(prefab, position, facing);
                    var projectile = thrown.GetComponent<ItemProjectile>();
                    if (projectile != null) projectile.Launch(direction, owner, user);
                    break;

                case ItemType.Textbook:
                    if (catalog.textbook == null) return;
                    var book = Object.Instantiate(catalog.textbook, position, facing);
                    var trap = book.GetComponent<TextbookTrap>();
                    if (trap != null) trap.Drop(user);
                    break;
            }
        }
    }
}
