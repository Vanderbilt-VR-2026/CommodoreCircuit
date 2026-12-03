using System;
using System.Collections.Generic;
using CommodoreCircuit.Race;
using CommodoreCircuit.Scooter;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using static CommodoreCircuit.Interactables.InteractableUtil;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// The one item a racer is holding. <see cref="ItemBox"/> gives a random one
    /// (after a short roulette), and B / Y (E on the keyboard) uses it.
    ///
    /// The held item floats, spinning, just below eye level in front of the bars, so
    /// the rider sees it without a HUD panel. It's placed from the scooter's heading,
    /// not the head, so it doesn't swim when you look around.
    ///
    /// Added to the scooter automatically by <see cref="ScooterController"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class RacerInventory : MonoBehaviour
    {
        [Header("Odds (x = when leading, y = when last)")]
        [Tooltip("Relative chances. Racers further back get better items. Solo races use the midpoint.")]
        public Vector2 speedCookieWeight = new Vector2(25f, 40f);
        public Vector2 mealSwipeWeight = new Vector2(35f, 15f);
        public Vector2 cannonWeight = new Vector2(10f, 35f);
        public Vector2 textbookWeight = new Vector2(30f, 10f);
        public Vector2 frisbeeWeight = new Vector2(15f, 25f);

        [Header("Using items")]
        public float cookieBoostMultiplier = 1.4f;
        public float cookieBoostDuration = 2f;
        public float shieldDuration = 8f;
        [Tooltip("Cannonballs and frisbees start this far ahead of the scooter (m).")]
        public float cannonSpawnAhead = 1.6f;
        [Tooltip("Textbooks land this far behind the scooter (m).")]
        public float textbookDropBehind = 1.6f;

        [Header("Roulette")]
        public float rouletteSeconds = 1.2f;
        public float rouletteTick = 0.1f;

        [Header("Held item display")]
        [Tooltip("Metres ahead of the eyes, along the scooter's heading.")]
        public float displayDistance = 0.8f;
        [Tooltip("Metres below eye level.")]
        public float displayDrop = 0.35f;
        [Tooltip("Largest side of the shown item (m).")]
        public float displaySize = 0.16f;
        public float displaySpin = 90f;

        public ItemType Held { get; private set; }
        public bool IsRolling => rollEndsAt > 0f;
        /// <summary>Raised when the held item changes (including to None when used).</summary>
        public event Action<ItemType> HeldChanged;

        static readonly ItemType[] AllItems = { ItemType.SpeedCookie, ItemType.MealSwipe, ItemType.Cannon, ItemType.Textbook, ItemType.Frisbee };
        readonly List<RaceStanding> standings = new List<RaceStanding>();
        readonly Dictionary<ItemType, GameObject> displays = new Dictionary<ItemType, GameObject>();

        InputAction useAction;
        IRacerEffects effects;
        ScooterController scooter;
        AudioSource audioSource;

        ItemType rolled;
        float rollEndsAt = -1f;
        float nextTick;
        int tickIndex;

        Transform displayRoot;
        Transform spinPivot;
        TextMeshPro label;
        Camera cachedCamera;

        void Awake()
        {
            effects = GetComponent<IRacerEffects>();
            scooter = GetComponent<ScooterController>();

            useAction = new InputAction("UseItem", InputActionType.Button);
            useAction.AddBinding("<XRController>{RightHand}/{SecondaryButton}");   // B
            useAction.AddBinding("<XRController>{LeftHand}/{SecondaryButton}");    // Y
            useAction.AddBinding("<Keyboard>/e");

            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
        }

        void OnEnable()
        {
            useAction.performed += OnUse;
            useAction.Enable();
        }

        void OnDisable()
        {
            useAction.performed -= OnUse;
            useAction.Disable();
        }

        void OnDestroy()
        {
            useAction?.Dispose();
            if (displayRoot != null) Destroy(displayRoot.gameObject);
        }

        // ------------------------------------------------------------ getting items

        /// <summary>Starts the roulette. Ignored if already holding or rolling (the box still breaks).</summary>
        public void GiveRandomItem()
        {
            if (Held != ItemType.None || IsRolling) return;
            rolled = PickItem(BackOfPack());
            rollEndsAt = Time.time + rouletteSeconds;
            nextTick = 0f;
            RaceHaptics.Pulse(0.3f, 0.05f);
        }

        /// <summary>0 = leading, 1 = last. 0.5 when racing alone.</summary>
        float BackOfPack()
        {
            var session = RaceSession.Current;
            if (session == null) return 0.5f;
            session.GetStandings(standings);
            if (standings.Count <= 1) return 0.5f;
            foreach (var s in standings)
                if (s.IsLocal) return (s.Position - 1) / (float)(standings.Count - 1);
            return 0.5f;
        }

        ItemType PickItem(float back)
        {
            float cookie = Mathf.Lerp(speedCookieWeight.x, speedCookieWeight.y, back);
            float meal = Mathf.Lerp(mealSwipeWeight.x, mealSwipeWeight.y, back);
            float cannon = Mathf.Lerp(cannonWeight.x, cannonWeight.y, back);
            float book = Mathf.Lerp(textbookWeight.x, textbookWeight.y, back);
            float frisbee = Mathf.Lerp(frisbeeWeight.x, frisbeeWeight.y, back);
            // No frisbee prefab yet (catalog not rebuilt): leave it out rather than hand over a dud.
            var catalog = ItemCatalog.Instance;
            if (catalog == null || catalog.frisbee == null) frisbee = 0f;
            float roll = UnityEngine.Random.value * (cookie + meal + cannon + book + frisbee);
            if ((roll -= cookie) < 0f) return ItemType.SpeedCookie;
            if ((roll -= meal) < 0f) return ItemType.MealSwipe;
            if ((roll -= cannon) < 0f) return ItemType.Cannon;
            if ((roll -= book) < 0f) return ItemType.Textbook;
            return ItemType.Frisbee;
        }

        void Update()
        {
            // A new race (solo restart) starts empty-handed.
            var session = RaceSession.Current;
            if (session != null && session.Phase <= RacePhase.Countdown && (Held != ItemType.None || IsRolling))
                Clear();

            if (!IsRolling) return;

            if (Time.time >= rollEndsAt)
            {
                rollEndsAt = -1f;
                SetHeld(rolled);
                audioSource.PlayOneShot(RaceTones.Get(0.07f, 784f, 1175f), 0.7f);
                RaceHaptics.Pulse(0.4f, 0.08f);
                return;
            }

            if (Time.time >= nextTick)
            {
                nextTick = Time.time + rouletteTick;
                tickIndex = (tickIndex + 1) % AllItems.Length;
                ShowDisplay(AllItems[tickIndex], "");
                audioSource.PlayOneShot(RaceTones.Get(0.03f, 1047f + tickIndex * 110f), 0.35f);
            }
        }

        void SetHeld(ItemType type)
        {
            Held = type;
            ShowDisplay(type, type == ItemType.None ? "" : ItemCatalog.DisplayName(type) + "\n<size=70%>B / Y TO USE</size>");
            HeldChanged?.Invoke(type);
        }

        /// <summary>Drops whatever is held or rolling (e.g. on a new race).</summary>
        public void Clear()
        {
            rollEndsAt = -1f;
            SetHeld(ItemType.None);
        }

        // ------------------------------------------------------------ using items

        void OnUse(InputAction.CallbackContext _) => UseHeld();

        public void UseHeld()
        {
            if (Held == ItemType.None || IsRolling) return;
            if (scooter != null && scooter.InputLocked) return;   // countdown, paused or finished

            ItemType type = Held;
            SetHeld(ItemType.None);

            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : Vector3.forward;

            switch (type)
            {
                case ItemType.SpeedCookie:
                    effects?.ApplyBoost(cookieBoostMultiplier, cookieBoostDuration);
                    PlayPickupSound(type, RaceTones.Get(0.045f, 523f, 659f, 784f, 1047f, 1319f));
                    break;

                case ItemType.MealSwipe:
                    effects?.GrantShield(shieldDuration);
                    PlayPickupSound(type, RaceTones.Get(0.07f, 587f, 784f, 1175f));
                    break;

                case ItemType.Cannon:
                {
                    Vector3 pos = transform.position + forward * cannonSpawnAhead + Vector3.up * 0.5f;
                    ItemSpawner.Spawn(type, pos, forward, true, effects);
                    NetworkRacer.BroadcastItem(type, pos, forward);
                    audioSource.PlayOneShot(RaceTones.Get(0.05f, 196f, 392f, 784f), 0.8f);
                    RaceHaptics.Pulse(0.6f, 0.1f);
                    break;
                }

                case ItemType.Frisbee:
                {
                    Vector3 pos = transform.position + forward * cannonSpawnAhead + Vector3.up * 0.7f;
                    ItemSpawner.Spawn(type, pos, forward, true, effects);
                    NetworkRacer.BroadcastItem(type, pos, forward);
                    audioSource.PlayOneShot(RaceTones.Get(0.04f, 659f, 880f, 1175f), 0.7f);   // whoosh up
                    RaceHaptics.Pulse(0.4f, 0.08f);
                    break;
                }

                case ItemType.Textbook:
                {
                    Vector3 pos = transform.position - forward * textbookDropBehind;
                    ItemSpawner.Spawn(type, pos, forward, true, effects);
                    NetworkRacer.BroadcastItem(type, pos, forward);
                    audioSource.PlayOneShot(RaceTones.Get(0.06f, 523f, 392f), 0.6f);
                    break;
                }
            }
        }

        // Same sound as grabbing that power-up off the track (its PowerUp's Pickup Audio),
        // so it follows whatever clip the team assigns. Falls back to a generated tone.
        void PlayPickupSound(ItemType type, AudioClip fallback)
        {
            var catalog = ItemCatalog.Instance;
            var prefab = catalog != null ? catalog.PrefabFor(type) : null;
            var powerUp = prefab != null ? prefab.GetComponentInChildren<PowerUp>(true) : null;
            var source = powerUp != null ? powerUp.pickupAudio : null;
            AudioClip clip = source != null && source.clip != null ? source.clip : fallback;
            float vol = source != null && source.clip != null ? source.volume : 0.7f;
            if (clip != null) audioSource.PlayOneShot(clip, vol);
        }

        // ------------------------------------------------------------ display

        void ShowDisplay(ItemType type, string text)
        {
            EnsureDisplayRoot();
            foreach (var pair in displays) if (pair.Value != null) pair.Value.SetActive(pair.Key == type);
            if (type != ItemType.None && !displays.ContainsKey(type)) displays[type] = BuildDisplay(type);
            if (label != null) label.text = text;
        }

        GameObject BuildDisplay(ItemType type)
        {
            var catalog = ItemCatalog.Instance;
            var copy = MakeDisplayCopy(catalog != null ? catalog.PrefabFor(type) : null, spinPivot);
            if (copy == null) return null;
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            FitTo(copy, displaySize);
            return copy;
        }

        void EnsureDisplayRoot()
        {
            if (displayRoot != null) return;
            // Its own root object, not a child of the scooter, so other players' copies
            // of our scooter (RemoteRacerVisual) never pick it up.
            displayRoot = new GameObject("Held Item Display").transform;
            spinPivot = new GameObject("Spin").transform;
            spinPivot.SetParent(displayRoot, false);

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(displayRoot, false);
            labelGo.transform.localPosition = new Vector3(0f, -displaySize * 0.85f, 0f);
            label = labelGo.AddComponent<TextMeshPro>();
            var catalog = ItemCatalog.Instance;
            if (catalog != null && catalog.labelFont != null) label.font = catalog.labelFont;
            label.fontSize = 0.22f;                    // TMP 3D: fontSize 1 is about 0.1 m tall
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.color = new Color(1f, 0.85f, 0.35f);
            label.rectTransform.sizeDelta = new Vector2(0.6f, 0.1f);
            label.text = "";
        }

        void LateUpdate()
        {
            if (displayRoot == null) return;
            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled) cachedCamera = Camera.main;
            if (cachedCamera == null) return;

            Transform eye = cachedCamera.transform;
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : Vector3.forward;
            Vector3 pos = eye.position + forward * displayDistance + Vector3.down * displayDrop;
            Vector3 look = pos - eye.position;
            displayRoot.SetPositionAndRotation(pos, Quaternion.LookRotation(look, Vector3.up));

            float spin = IsRolling ? displaySpin * 4f : displaySpin;
            spinPivot.Rotate(Vector3.up, spin * Time.deltaTime, Space.Self);
        }
    }
}
