using System.Collections.Generic;
using CommodoreCircuit.Interactables;
using UnityEngine;

namespace CommodoreCircuit.Race
{
    /// <summary>
    /// Lets a bot use mystery box items, the way a player would. BotRacer.Create adds it.
    ///
    /// Driving through an <see cref="ItemBox"/> gives a random item after the same roulette
    /// delay players get, with the same odds (racers further back get better items). Then the bot
    /// waits for a good moment:
    ///   - Speed Cookie: when it isn't drifting, or right away when it's near the back,
    ///   - Meal Swipe: after a short while (a shield is no use sitting in the pocket),
    ///   - Cannon / Frisbee: when a racer is in front of it and in range,
    ///   - Textbook: when a racer is close behind it.
    /// If no good moment comes it uses the item anyway after <see cref="patience"/> seconds.
    ///
    /// Online, only the master's copy of the bot (the one that drives it) gets and uses items.
    /// Thrown and dropped items go out through NetworkRacer.BroadcastItem like a player's, so
    /// everyone sees them, and the master's copy deals the hits.
    /// </summary>
    [RequireComponent(typeof(BotRacer))]
    public class BotItems : MonoBehaviour
    {
        [Header("Odds (x = when leading, y = when last), same as RacerInventory")]
        public Vector2 speedCookieWeight = new Vector2(25f, 40f);
        public Vector2 mealSwipeWeight = new Vector2(35f, 15f);
        public Vector2 cannonWeight = new Vector2(10f, 35f);
        public Vector2 textbookWeight = new Vector2(30f, 10f);
        public Vector2 frisbeeWeight = new Vector2(15f, 25f);

        [Header("Using items, same as RacerInventory")]
        public float cookieBoostMultiplier = 1.4f;
        public float cookieBoostDuration = 2f;
        public float shieldDuration = 8f;
        public float cannonSpawnAhead = 1.6f;
        public float textbookDropBehind = 1.6f;
        public float rouletteSeconds = 1.2f;

        [Header("Decisions")]
        [Tooltip("Seconds the bot waits after getting an item before it may use it.")]
        public Vector2 thinkTime = new Vector2(0.4f, 1.5f);
        [Tooltip("Uses the item anyway after this many seconds of holding it.")]
        public float patience = 8f;
        [Tooltip("Fires a cannonball or frisbee at racers within this distance ahead (m)...")]
        public float fireRange = 25f;
        [Tooltip("...and within this many degrees of its heading.")]
        public float fireCone = 15f;
        [Tooltip("Drops a textbook when a racer is within this distance behind (m).")]
        public float dropRange = 10f;
        [Tooltip("At or behind this fraction of the pack (0 = leading, 1 = last), cookies are eaten right away.")]
        [Range(0f, 1f)] public float hungryWhenBehind = 0.6f;

        public ItemType Held { get; private set; }

        private static readonly List<RaceStanding> Standings = new List<RaceStanding>();
        private static readonly List<Vector3> Remote = new List<Vector3>();

        private BotRacer bot;
        private RacerEffects effects;
        private ItemType rolled;
        private float rollEndsAt = -1f;
        private float useAfter;
        private float heldSince;

        private void Awake()
        {
            bot = GetComponent<BotRacer>();
            effects = GetComponent<RacerEffects>();
        }

        /// <summary>Called by ItemBox. Ignored if already holding or rolling, or on a copy this client doesn't drive.</summary>
        public void GiveRandomItem()
        {
            if (!bot.Driving || Held != ItemType.None || rollEndsAt > 0f) return;
            rolled = PickItem(BackOfPack());
            rollEndsAt = Time.time + rouletteSeconds;
        }

        private void Update()
        {
            var session = RaceSession.Current;
            // A new race starts empty-handed; a copy we stopped driving drops its item.
            if (session == null || session.Phase <= RacePhase.Countdown || !bot.Driving)
            {
                Held = ItemType.None;
                rollEndsAt = -1f;
                return;
            }
            if (session.Phase != RacePhase.Racing || bot.Finished) return;

            if (rollEndsAt > 0f)
            {
                if (Time.time < rollEndsAt) return;
                rollEndsAt = -1f;
                Held = rolled;
                heldSince = Time.time;
                useAfter = Time.time + Random.Range(thinkTime.x, thinkTime.y);
            }

            if (Held == ItemType.None || Time.time < useAfter) return;
            if (Time.time - heldSince >= patience || GoodMoment(Held)) Use();
        }

        private bool GoodMoment(ItemType type)
        {
            Vector3 forward = bot.Heading;
            switch (type)
            {
                case ItemType.SpeedCookie:
                    // Not mid-drift or mid-spin (the body is turned off its heading), unless it's desperate.
                    return BackOfPack() >= hungryWhenBehind || Mathf.Abs(Vector3.SignedAngle(Flat(transform.forward), forward, Vector3.up)) < 8f;
                case ItemType.MealSwipe:
                    return Time.time - heldSince > 2f;
                case ItemType.Cannon:
                case ItemType.Frisbee:
                    return AnyRacer(forward, fireRange, fireCone);
                case ItemType.Textbook:
                    return AnyRacer(-forward, dropRange, 40f);
            }
            return true;
        }

        // Is any other racer (bot, our player, or another player) in this direction and range?
        private bool AnyRacer(Vector3 direction, float range, float cone)
        {
            float cosCone = Mathf.Cos(cone * Mathf.Deg2Rad);
            Vector3 me = transform.position;
            foreach (RacerEffects racer in RacerEffects.All)
                if (racer && racer != effects && InView(me, racer.transform.position, direction, range, cosCone)) return true;
            Remote.Clear();
            NetworkRacer.GetRemoteBodies(Remote);
            foreach (Vector3 p in Remote)
                if (InView(me, p, direction, range, cosCone)) return true;
            return false;
        }

        private static bool InView(Vector3 from, Vector3 to, Vector3 direction, float range, float cosCone)
        {
            Vector3 d = Flat(to - from);
            float sq = d.sqrMagnitude;
            if (sq > range * range || sq < 0.25f) return false;
            return Vector3.Dot(d / Mathf.Sqrt(sq), direction) >= cosCone;
        }

        private void Use()
        {
            ItemType type = Held;
            Held = ItemType.None;
            Vector3 forward = bot.Heading;
            Vector3 at = transform.position;

            switch (type)
            {
                case ItemType.SpeedCookie:
                    effects.ApplyBoost(cookieBoostMultiplier, cookieBoostDuration);
                    Play(at, RaceTones.Get(0.045f, 523f, 659f, 784f, 1047f, 1319f), 0.6f);
                    break;

                case ItemType.MealSwipe:
                    effects.GrantShield(shieldDuration);
                    Play(at, RaceTones.Get(0.07f, 587f, 784f, 1175f), 0.6f);
                    break;

                case ItemType.Cannon:
                case ItemType.Frisbee:
                {
                    float height = type == ItemType.Cannon ? 0.5f : 0.7f;
                    Vector3 pos = at + forward * cannonSpawnAhead + Vector3.up * height;
                    ItemSpawner.Spawn(type, pos, forward, true, effects);
                    NetworkRacer.BroadcastItem(type, pos, forward);
                    Play(at, type == ItemType.Cannon ? RaceTones.Get(0.05f, 196f, 392f, 784f) : RaceTones.Get(0.04f, 659f, 880f, 1175f), 0.7f);
                    break;
                }

                case ItemType.Textbook:
                {
                    Vector3 pos = at - forward * textbookDropBehind;
                    ItemSpawner.Spawn(type, pos, forward, true, effects);
                    NetworkRacer.BroadcastItem(type, pos, forward);
                    Play(at, RaceTones.Get(0.06f, 523f, 392f), 0.5f);
                    break;
                }
            }
        }

        // 0 = leading, 1 = last, from the session's standings.
        private float BackOfPack()
        {
            var session = RaceSession.Current;
            if (session == null) return 0.5f;
            session.GetStandings(Standings);
            if (Standings.Count <= 1) return 0.5f;
            int ahead = 0;
            foreach (RaceStanding s in Standings)
                if (s.Distance > bot.RaceDistance) ahead++;
            return ahead / (float)(Standings.Count - 1);
        }

        private ItemType PickItem(float back)
        {
            float cookie = Mathf.Lerp(speedCookieWeight.x, speedCookieWeight.y, back);
            float meal = Mathf.Lerp(mealSwipeWeight.x, mealSwipeWeight.y, back);
            float cannon = Mathf.Lerp(cannonWeight.x, cannonWeight.y, back);
            float book = Mathf.Lerp(textbookWeight.x, textbookWeight.y, back);
            float frisbee = Mathf.Lerp(frisbeeWeight.x, frisbeeWeight.y, back);
            var catalog = ItemCatalog.Instance;
            if (catalog == null || catalog.frisbee == null) frisbee = 0f;
            if (catalog == null || catalog.cannonball == null) cannon = 0f;
            if (catalog == null || catalog.textbook == null) book = 0f;
            float roll = Random.value * (cookie + meal + cannon + book + frisbee);
            if ((roll -= cookie) < 0f) return ItemType.SpeedCookie;
            if ((roll -= meal) < 0f) return ItemType.MealSwipe;
            if ((roll -= cannon) < 0f) return ItemType.Cannon;
            if ((roll -= book) < 0f) return ItemType.Textbook;
            return ItemType.Frisbee;
        }

        private static void Play(Vector3 at, AudioClip clip, float volume)
        {
            if (clip) AudioSource.PlayClipAtPoint(clip, at, volume);
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
