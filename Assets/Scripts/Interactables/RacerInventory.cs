using System;
using System.Collections.Generic;
using CommodoreCircuit.Race;
using CommodoreCircuit.Scooter;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static CommodoreCircuit.Interactables.InteractableUtil;

namespace CommodoreCircuit.Interactables
{
    /// <summary>
    /// The one item a racer is holding. <see cref="ItemBox"/> gives a random one
    /// (after a short roulette), and B (E on the keyboard) uses it.
    ///
    /// In first person the held item shows on a small screen mounted above the handlebar.
    /// In third person it floats, spinning, just below eye level ahead of the scooter.
    /// Both are placed from the scooter, not the head, so they don't swim when you look around.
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

        [Header("Handlebar screen (first person)")]
        [Tooltip("Centre of the screen, relative to the handlebar.")]
        public Vector3 screenAboveBars = new Vector3(0f, 0.17f, 0.02f);
        [Tooltip("Width and height of the screen (m).")]
        public Vector2 screenSize = new Vector2(0.26f, 0.2f);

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
        GameObject screen;
        bool onScreen;

        void Awake()
        {
            effects = GetComponent<IRacerEffects>();
            scooter = GetComponent<ScooterController>();

            useAction = new InputAction("UseItem", InputActionType.Button);
            useAction.AddBinding("<XRController>{RightHand}/{SecondaryButton}");   // B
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
            ShowDisplay(type, type == ItemType.None ? "" : ItemCatalog.DisplayName(type) + "\n<size=70%>B TO USE</size>");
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

        // A dark panel with a gold edge, behind the item.
        void BuildScreen()
        {
            screen = new GameObject("Screen", typeof(RectTransform));
            screen.transform.SetParent(displayRoot, false);
            screen.transform.localPosition = new Vector3(0f, 0f, 0.07f);   // behind the item
            var canvas = screen.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)screen.transform;
            rect.sizeDelta = screenSize * 1000f;   // 1 unit = 1 mm
            rect.localScale = Vector3.one * 0.001f;
            Panel(rect, screenSize * 1000f + Vector2.one * 8f, new Color32(0xCF, 0xAE, 0x70, 0xFF));
            Panel(rect, screenSize * 1000f, new Color(0.05f, 0.06f, 0.08f, 1f));
            screen.SetActive(false);
        }

        static void Panel(Transform parent, Vector2 size, Color color)
        {
            var go = new GameObject("Panel", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            ((RectTransform)go.transform).sizeDelta = size;
            var image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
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
            BuildScreen();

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
            bool firstPerson = scooter != null && scooter.HasHandlebarPose && !ThirdPersonView.Enabled && !VictoryOverlook.Active;
            // The screen is part of the scooter, so it's there even before the first item.
            if (firstPerson) EnsureDisplayRoot();
            if (displayRoot == null) return;
            if (firstPerson != onScreen) UseScreenLayout(firstPerson);
            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled) cachedCamera = Camera.main;
            if (cachedCamera == null) return;

            Transform eye = cachedCamera.transform;
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : Vector3.forward;
            Vector3 pos = firstPerson
                ? scooter.transform.TransformPoint(scooter.BarsMountLocal + screenAboveBars)
                : eye.position + forward * displayDistance + Vector3.down * displayDrop;
            Vector3 look = pos - eye.position;
            displayRoot.SetPositionAndRotation(pos, Quaternion.LookRotation(look, Vector3.up));

            float spin = IsRolling ? displaySpin * 4f : displaySpin;
            spinPivot.Rotate(Vector3.up, spin * Time.deltaTime, Space.Self);
        }

        // On the screen the item and its name fit inside the panel; floating, the name hangs below.
        void UseScreenLayout(bool on)
        {
            onScreen = on;
            screen.SetActive(on);
            spinPivot.localPosition = on ? new Vector3(0f, 0.028f, 0f) : Vector3.zero;
            spinPivot.localScale = Vector3.one * (on ? 0.7f : 1f);
            label.transform.localPosition = on ? new Vector3(0f, -0.062f, 0.05f) : new Vector3(0f, -displaySize * 0.85f, 0f);
        }
    }
}
