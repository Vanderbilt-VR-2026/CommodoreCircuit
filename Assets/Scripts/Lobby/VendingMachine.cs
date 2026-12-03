using System.Collections;
using System.Collections.Generic;
using CommodoreCircuit.Audio;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CommodoreCircuit.Lobby
{
    /// <summary>
    /// The lobby's free, never-empty vending machine. Each keypad button (VendingButton) calls
    /// Dispense with its snack number, and a moment later that snack drops into the pickup tray.
    ///
    /// In a Fusion room the snack is spawned on the network, so everyone sees it and anyone can
    /// grab it. Before joining a room it's a local copy. Each player keeps at most
    /// maxItemsPerPlayer snacks; dispensing more removes their oldest one that nobody is holding.
    /// In desktop mode a mouse click on a button presses it.
    /// Built by VendingMachineBuilder.
    /// </summary>
    public class VendingMachine : MonoBehaviour
    {
        [Tooltip("The networked snack prefab (Assets/Prefabs/Lobby/Vending Item.prefab).")]
        public NetworkObject itemPrefab;
        [Tooltip("Where snacks appear, inside the pickup tray.")]
        public Transform dispensePoint;
        public int maxItemsPerPlayer = 12;
        public float cooldown = 0.4f;
        [Tooltip("Time between pressing and the snack dropping, like the coil turning.")]
        public float dropDelay = 0.35f;

        [Header("Sound (optional)")]
        public AudioClip pressClip;
        public AudioClip dropClip;
        [Range(0f, 1f)] public float volume = 0.8f;

        private readonly List<VendingItem> mine = new List<VendingItem>();
        private AudioSource source;
        private float nextDispense;

        private void Awake()
        {
            source = GetComponent<AudioSource>();
            if (!source) source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.minDistance = 1f;
            source.maxDistance = 12f;
            GameAudio.Route(source, GameAudio.Channel.Sfx);
        }

        private void Update()
        {
            // Desktop testers can't poke, so let a mouse click press the button under the cursor.
            if (!DesktopModeFallback.IsDesktopMode || Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;
            Camera cam = Camera.main;
            if (!cam) return;
            Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore))
            {
                var button = hit.collider.GetComponent<VendingButton>();
                if (button && button.machine == this) button.Press();
            }
        }

        public void Dispense(int index)
        {
            if (Time.time < nextDispense || !itemPrefab || !dispensePoint) return;
            nextDispense = Time.time + cooldown;
            if (pressClip) source.PlayOneShot(pressClip, volume);
            StartCoroutine(DropAfterDelay(index));
        }

        private IEnumerator DropAfterDelay(int index)
        {
            yield return new WaitForSeconds(dropDelay);

            Vector3 position = dispensePoint.position;
            Quaternion rotation = dispensePoint.rotation * Quaternion.Euler(0f, Random.Range(-30f, 30f), 0f);
            VendingItem item;

            NetworkRunner runner = ActiveRunner();
            if (runner)
            {
                // Set the snack before it's sent, so every client spawns it already showing the right model.
                NetworkObject spawned = runner.Spawn(itemPrefab, position, rotation,
                    onBeforeSpawned: (r, obj) => obj.GetComponent<VendingItem>().ItemIndex = index);
                item = spawned ? spawned.GetComponent<VendingItem>() : null;
            }
            else
            {
                item = Instantiate(itemPrefab, position, rotation).GetComponent<VendingItem>();
                if (item) item.SetLocal(index);
            }
            if (!item) yield break;

            if (dropClip) source.PlayOneShot(dropClip, volume * 0.7f);
            TrimOldItems(item);
        }

        // Unlimited, but not a pile of thousands: past the cap, the oldest one nobody is holding goes.
        private void TrimOldItems(VendingItem newest)
        {
            mine.RemoveAll(i => !i);
            mine.Add(newest);
            for (int i = 0; i < mine.Count && mine.Count > maxItemsPerPlayer; )
            {
                if (!mine[i].IsHeld && mine[i].Discard()) mine.RemoveAt(i);
                else i++;
            }
        }

        private static NetworkRunner ActiveRunner()
        {
            foreach (NetworkRunner runner in NetworkRunner.Instances)
                if (runner && runner.IsRunning) return runner;
            return null;
        }
    }
}
