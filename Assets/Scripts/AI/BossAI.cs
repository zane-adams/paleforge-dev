using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

// The tentacle boss. Put this on the boss's root object (with a NavMeshAgent).
// He keeps his eyes on the player and slowly circles them, then picks an attack:
//   Stomp: walks up to the player, lifts a foot high and slams it down. Knocks the player over if it lands.
//   Tentacle grab: a few tentacles stretch out slowly toward the player, fanned out so they're harder to shoot.
//     Shoot every one of them and the attack fails. If one reaches the player it grabs them,
//     lifts them up, slams them into the floor a few times and throws them (seen in first person).
// Needs: the Animator using the DrownedBoss controller (Humanoid avatar), TentacleSway (added if missing),
// and a baked NavMesh. The stomp is procedural (foot IK), so no stomp clip is needed.
[RequireComponent(typeof(NavMeshAgent))]
public class BossAI : MonoBehaviour, IShootable
{
    public enum State { Circle, StompApproach, Stomp, Grab, Holding, Recover, Lash, Whip, Anchor, Punish, Debris, Barrage, ChaseGrab, ZombieThrow, Eat, BarrelThrow }

    [Header("References (found automatically if empty)")]
    public Transform player;
    public Animator animator;
    public TentacleSway tentacles;

    [Header("Health")]
    [Tooltip("On-screen health bar, for testing. Can be switched on and off during play.")]
    public bool showHealthBar = true;
    [Tooltip("Phase 1: shoot him anywhere. At 0 he turns into the rolling tentacle ball.")]
    public float phase1Health = 600f;
    [Tooltip("Shots to his tentacles count this much (body shots count fully).")]
    [Range(0f, 1f)] public float tentacleDamageShare = 0.5f;
    [Tooltip("Phase 2: the tentacle ball. At 0 he's beaten.")]
    public float phase2Health = 500f;
    public UnityEvent onPhase2;
    public UnityEvent onDefeated;

    [Header("Phase 2: Tentacle Ball")]
    [Tooltip("Size of the ball (metres from the middle to the outside).")]
    public float ballRadius = 1.8f;
    [Tooltip("How much bigger (and thicker) the tentacles grow.")]
    public float ballGrowth = 2.5f;
    [Tooltip("Extra copies of every tentacle for the ball, so it's a dense mass (2 = three times as many).")]
    [Range(0, 5)] public int ballCopies = 2;
    [Tooltip("When the ball is beaten, the arena's hanging zombies that have come down burst apart (a ripple outward from him). Other zombies are left alone.")]
    public bool explodeZombiesOnDeath = true;
    [Tooltip("Seconds per metre for the ripple to reach each zombie.")]
    public float zombieBurstDelay = 0.06f;
    [Tooltip("Seconds the ball takes to deflate when he's beaten, before his body drops as a ragdoll.")]
    public float deflateTime = 2f;
    [Tooltip("Seconds of screaming and growing before it starts rolling.")]
    public float transformTime = 3.5f;
    [Tooltip("Phase 2 pace. Below 1 = slower rolling and longer warnings, above 1 = faster and shorter. 1 = as set below.")]
    [Range(0.5f, 2f)] public float pace = 0.85f;
    [Tooltip("Chance he goes straight into another charge with only a short rev-up.")]
    [Range(0f, 1f)] public float chainChance = 0.2f;
    public float rollSpeed = 6.5f;
    public float rollAcceleration = 10f;
    [Tooltip("Pause before each charge, spinning in place. This is the player's warning.")]
    public float chargeWindUp = 0.8f;
    [Tooltip("He aims for a point this far past the player, so he rolls through them.")]
    public float chargeOvershoot = 5f;
    [Tooltip("A charge ends after this long even if he hasn't arrived.")]
    public float chargeMaxTime = 3.5f;
    [Tooltip("How much he aims ahead of where the player is running.")]
    [Range(0f, 1f)] public float chargeLead = 0.5f;
    public float rollDamage = 30f;

    [Header("Phase 2 Moves (higher = more often, 0 = never)")]
    public float chargeWeight = 1f;
    public float spiralWeight = 0.6f;
    public float spikeWeight = 0.8f;
    public float runUpWeight = 0.7f;
    public float ballBarrageWeight = 0.8f;

    [Tooltip("After he knocks the player down, he rolls off this far before coming again.")]
    public float retreatDistance = 9f;

    [Header("Phase 2: Chunk Barrage (uses the Debris Barrage settings for timing and aim)")]
    [Tooltip("Total chunks thrown.")]
    public int ballBarrageShots = 8;
    [Tooltip("Only used if the player is at least this far from the ball's edge.")]
    public float ballBarrageMinRange = 4f;

    [Header("Phase 2: Run-Up Charge")]
    [Tooltip("He rolls back this far from the player before charging (metres).")]
    public float runUpDistance = 14f;
    [Tooltip("Gives up backing off after this long and charges from wherever he is.")]
    public float runUpBackOffTime = 5f;
    [Tooltip("Seconds of furious spinning before he goes. This is the warning.")]
    public float runUpRev = 1.4f;
    [Tooltip("Top speed of the run-up charge.")]
    public float runUpSpeed = 12f;
    [Tooltip("How fast he builds speed. Low = he's slow at first and keeps getting faster the further he goes.")]
    public float runUpAcceleration = 5f;
    public float runUpDamage = 40f;

    [Header("Phase 2: Spike Burst")]
    [Tooltip("Only used if the player is within this distance of the ball's edge.")]
    public float spikeUseRange = 4f;
    [Tooltip("He stops, shivers and swells this long before the spikes shoot out. This is the warning.")]
    public float spikeWindUp = 0.9f;
    [Tooltip("How far the spikes reach, compared to the ball's size (2 = twice the ball's radius).")]
    public float spikeLength = 2.2f;
    public float spikeHold = 0.4f;
    public float spikeDamage = 25f;

    [Header("Phase 2: Spiral In")]
    [Tooltip("He circles the player at this distance to start, then closes in.")]
    public float spiralStartDistance = 8f;
    [Tooltip("How fast the circle closes (metres per second).")]
    public float spiralTighten = 1.2f;
    public float spiralSpeed = 5.5f;
    public float spiralMaxTime = 7f;

    [Header("Phase 2: Shed Tentacles")]
    [Tooltip("Every time the ball takes this much damage, a tentacle breaks off.")]
    public float shedEvery = 60f;
    [Tooltip("Most pieces on the floor at once.")]
    public int shedMax = 8;
    [Tooltip("Shots to kill a piece (a pistol shot is 25).")]
    public float shedHealth = 25f;
    [Tooltip("A piece lashes at the player's legs within this distance.")]
    public float shedReach = 1.6f;
    public float shedDamage = 8f;
    [Tooltip("Seconds before a piece shrivels away on its own.")]
    public float shedLifetime = 25f;
    [Tooltip("Extra reach past the ball's edge for knocking zombies flying (metres). Raise it if zombies slip past.")]
    public float zombieHitPadding = 1.5f;
    [Tooltip("A zombie is knocked flying if any ball tentacle comes this close to it (metres, grows with the tentacles).")]
    public float tentacleTouchRadius = 0.35f;
    [Tooltip("How fast the tentacles churn around the ball.")]
    public float churnSpeed = 40f;
    [Tooltip("How much each tentacle in the ball wriggles along its length (metres).")]
    public float ballWiggle = 0.35f;
    [Tooltip("How far the tentacle tips writhe around on the ball's surface (metres).")]
    public float ballWrithe = 0.4f;
    [Tooltip("How fast they wriggle and writhe.")]
    public float ballWiggleSpeed = 3f;

    [Header("Circling")]
    [Tooltip("How far from the player he likes to stay while circling.")]
    public float circleDistance = 6f;
    public float circleSpeed = 1.1f;
    [Tooltip("Degrees per second he turns to keep facing the player.")]
    public float turnSpeed = 120f;
    [Tooltip("He changes circling direction every few seconds (min, max).")]
    public Vector2 switchDirectionTime = new Vector2(3f, 7f);
    [Tooltip("Seconds between attacks (min, max).")]
    public Vector2 timeBetweenAttacks = new Vector2(2.5f, 5f);
    [Tooltip("If the player is closer than this, he mostly stomps or lashes.")]
    public float stompIfCloserThan = 3.5f;

    [Header("Attack Choice (higher = more often, 0 = never)")]
    public float stompWeight = 1f;
    public float grabWeight = 1.2f;
    public float lashWeight = 1f;
    public float whipWeight = 1f;
    public float anchorWeight = 0.8f;
    public float debrisWeight = 1f;
    public float barrageWeight = 1f;
    public float chaseGrabWeight = 1f;
    public float zombieThrowWeight = 1.2f;
    public float barrelThrowWeight = 1.3f;
    [Tooltip("Each attack (except the stomp) waits this long before he can use it again.")]
    public float attackCooldown = 6f;

    [Header("Animation")]
    [Tooltip("Walking speed of the walk clips, so the feet don't slide.")]
    public float animWalkSpeed = 1.5f;
    public float maxAnimSpeed = 2.2f;
    public float animDamp = 0.15f;

    [Header("Stomp")]
    public float stompApproachSpeed = 2.4f;
    [Tooltip("Stomps once the player is this close.")]
    public float stompRange = 1.8f;
    [Tooltip("Gives up walking over after this long.")]
    public float stompGiveUpTime = 5f;
    public bool stompWithRightFoot = true;
    [Tooltip("How high he lifts the foot (metres).")]
    public float stompLift = 1.1f;
    public float stompWindUp = 0.75f;
    public float stompHold = 0.15f;
    public float stompDrop = 0.12f;
    public float stompRecover = 0.8f;
    [Tooltip("The player is hit if they're this close to where the foot lands.")]
    public float stompRadius = 1.5f;
    public float stompDamage = 30f;
    [Tooltip("The camera shakes if the player is within this distance.")]
    public float stompShakeRange = 9f;

    [Header("Tentacle Grab")]
    [Tooltip("How many tentacles reach out.")]
    public int grabTentacles = 4;
    [Tooltip("Only tries the grab if the player is within this distance.")]
    public float grabRange = 11f;
    [Tooltip("How fast the tips creep toward the player (metres per second).")]
    public float reachSpeed = 1.4f;
    [Tooltip("How far apart he fans the tentacles out (metres).")]
    public float spread = 2.2f;
    [Tooltip("Damage each tentacle takes before it's beaten back. A pistol shot is 25.")]
    public float tentacleHealth = 45f;
    [Tooltip("Each hit knocks the tip this far back.")]
    public float hitPushBack = 0.9f;
    [Tooltip("The player is grabbed when a tip gets this close.")]
    public float grabRadius = 0.7f;
    [Tooltip("Gives up after this long. 0 = never, he keeps reaching until every tentacle is shot.")]
    public float grabGiveUpTime = 0f;
    [Tooltip("Seconds before he can try the grab again.")]
    public float grabCooldown = 6f;
    [Tooltip("Size of the shootable spot on each tentacle (metres).")]
    public float hitboxSize = 0.35f;
    public Color ichorColor = new Color(0.22f, 0.27f, 0.1f);

    [Header("Grab Tricks")]
    [Tooltip("Chance that one grab tentacle suddenly speeds up partway through. 0 = never.")]
    [Range(0f, 1f)] public float feintChance = 0.5f;
    [Tooltip("How much faster the feint tentacle goes during its lunge.")]
    public float feintBoost = 1.8f;
    [Tooltip("How long the lunge lasts before it slows back to normal (seconds).")]
    public float feintLength = 0.8f;
    [Tooltip("Chance that one grab tentacle curves wide and comes at the player from behind.")]
    [Range(0f, 1f)] public float reachAroundChance = 0.6f;
    [Tooltip("How wide it swings around the player (metres).")]
    public float reachAroundWidth = 3f;

    [Header("Combos")]
    [Tooltip("After a lash the player ducked under, follow up with a quick whip snap.")]
    public bool lashIntoWhip = true;
    [Tooltip("After landing from the ceiling, go straight into a fast grab.")]
    public bool anchorIntoGrab = true;
    [Tooltip("Combo whip timing compared to a normal one (0.5 = twice as fast).")]
    [Range(0.2f, 1f)] public float comboWhipTime = 0.5f;
    [Tooltip("Combo grab speed compared to a normal one.")]
    public float comboGrabSpeed = 2f;

    [Header("Grabbed")]
    [Tooltip("How high the player is lifted (metres above the floor).")]
    public float liftHeight = 3f;
    public int slams = 3;
    public float slamDamage = 12f;
    public float throwDamage = 10f;
    public float throwSpeed = 10f;
    public float throwUpSpeed = 5f;
    [Tooltip("Where the tentacle wraps around the player, measured up from their feet.")]
    public float waistHeight = 1f;

    [Header("Too Close (punish)")]
    [Tooltip("Getting this close to him is asking for it.")]
    public float punishRange = 2.3f;
    [Tooltip("How long the player can stay that close before he lashes out.")]
    public float punishDelay = 0.5f;
    [Tooltip("Can't do it again for this long.")]
    public float punishCooldown = 3f;
    [Tooltip("How many tentacles burst out at the player.")]
    public int punishTentacles = 5;
    [Tooltip("The quick curl back before they strike. Short, so it's hard to escape.")]
    public float punishWindUp = 0.3f;
    public float punishDamage = 20f;

    [Header("Chase (run, don't stop to shoot)")]
    [Tooltip("How fast he runs at the player. The player's sprint is about 5.2, so just under that means you can only escape by running.")]
    public float chaseSpeed = 4.6f;
    [Tooltip("How long he keeps chasing before he gives up (seconds).")]
    public float chaseDuration = 10f;
    [Tooltip("He swings once the player is this close. Once he swings, it always lands.")]
    public float chaseAttackRange = 2f;
    [Tooltip("Seconds into the swing when it lands.")]
    public float chaseHitTime = 0.4f;
    [Tooltip("Length of the swing before he can move again (about the attack clip's length).")]
    public float chaseSwingTime = 1.1f;
    public float chaseDamage = 30f;
    [Tooltip("Each shot slows him to this much of his speed for a moment.")]
    [Range(0f, 1f)] public float chaseShotSlow = 0.65f;
    public float chaseShotSlowTime = 0.4f;
    [Tooltip("Only used if the player is within this distance.")]
    public float chaseRange = 15f;

    [Header("Eating (a chance to get shots on him)")]
    [Tooltip("He gets hungry every so often (seconds, min and max). Then he goes and eats a dead zombie if there's one nearby.")]
    public Vector2 hungerTime = new Vector2(35f, 70f);
    [Tooltip("Only goes for bodies this close.")]
    public float eatSearchRange = 15f;
    [Tooltip("How long he eats for.")]
    public float eatTime = 6f;
    [Tooltip("He takes extra damage while eating (1.5 = 50% more).")]
    public float eatDamageMultiplier = 1.5f;
    [Tooltip("This much damage while he's eating makes him stop and come at the player.")]
    public float eatInterruptDamage = 120f;
    [Tooltip("Health he gets back from a meal (0 = none).")]
    public float eatHeal = 0f;
    [Tooltip("How many tentacles tear into the body.")]
    public int eatTentacles = 4;
    public AudioClip eatSound;

    [Header("Barrel Throw (shoot the barrel while he's holding it)")]
    [Tooltip("Only picks up exploding barrels this close to him.")]
    public float barrelGrabRange = 10f;
    public float barrelReachTime = 0.8f;
    [Tooltip("How long he holds it up before throwing. This is the window to shoot it in his grip.")]
    public float barrelLiftTime = 1.3f;
    [Tooltip("Seconds in the air. Longer = higher, slower throw.")]
    public float barrelFlightTime = 1.1f;

    [Header("Zombie Throw (rips a hanging zombie down and throws it)")]
    [Tooltip("Only grabs hanging zombies this close to him.")]
    public float zombieGrabRange = 9f;
    public float zombieReachTime = 0.9f;
    public float zombieLiftTime = 0.7f;
    [Tooltip("Seconds in the air. Longer = higher, slower throw.")]
    public float zombieFlightTime = 0.9f;
    [Tooltip("Damage if the zombie hits the player (it knocks them down).")]
    public float zombieThrowDamage = 20f;
    [Tooltip("Fastest he can throw a zombie (metres per second). Lower = softer; a far player may see it land short.")]
    public float zombieThrowSpeedCap = 11f;

    [Header("Sweeping Lash (crouch under it)")]
    [Tooltip("How long the tentacle stretches for the sweep (metres).")]
    public float lashLength = 7f;
    [Tooltip("Height of the sweep above the floor. Standing players are hit, crouching ones aren't.")]
    public float lashHeight = 1.15f;
    [Tooltip("How wide the sweep goes each way (degrees).")]
    public float lashArc = 85f;
    public float lashWindUp = 0.9f;
    public float lashSweep = 0.55f;
    public float lashDamage = 18f;

    [Header("Whip Snap (long range, sidestep it)")]
    [Tooltip("Only used if the player is at least this far away.")]
    public float whipMinRange = 6f;
    public float whipRange = 16f;
    public float whipDrawBack = 0.5f;
    [Tooltip("The tentacle trembles this long before it snaps. It aims where the player was when the trembling started.")]
    public float whipTremble = 0.7f;
    public float whipSnap = 0.12f;
    [Tooltip("The player is hit if they're this close to the line it snaps along.")]
    public float whipRadius = 0.8f;
    public float whipDamage = 22f;

    [Header("Ceiling Anchor (pulls himself across the room)")]
    [Tooltip("Only used if the player is at least this far away.")]
    public float anchorMinRange = 7f;
    [Tooltip("Ceilings higher than this above him are too far to grab.")]
    public float anchorMaxCeiling = 14f;
    public int anchorTentacles = 3;
    [Tooltip("He lands this far short of the player.")]
    public float anchorLandShort = 3f;
    public float anchorReachTime = 0.8f;
    public float anchorPullTime = 1.1f;
    [Tooltip("How high he swings up while pulling (metres).")]
    public float anchorArc = 1.8f;
    [Tooltip("The landing hits the player if they're this close.")]
    public float anchorShockRadius = 2.5f;
    public float anchorDamage = 20f;

    [Header("Debris Throw (shoot it or step aside)")]
    public float debrisMinRange = 5f;
    [Tooltip("Looks for loose objects (with a Rigidbody) this close to him to throw. If there are none, he rips up the floor.")]
    public float debrisSearchRadius = 8f;
    [Tooltip("Loose objects heavier than this are left alone.")]
    public float debrisMaxMass = 60f;
    [Tooltip("Loose objects smaller than this are left alone (shell casings, magazines, gibs).")]
    public float debrisMinSize = 0.35f;
    [Tooltip("Size of a chunk ripped from the floor (metres).")]
    public float chunkSize = 0.7f;
    public float debrisReachTime = 0.7f;
    public float debrisLiftTime = 0.8f;
    [Tooltip("Seconds in the air. Longer = higher, slower arc that's easier to shoot.")]
    public float debrisFlightTime = 1.1f;
    public float debrisDamage = 22f;

    [Header("Debris Barrage (keep moving)")]
    public float barrageMinRange = 5f;
    [Tooltip("How many tentacles dig up and throw at once.")]
    public int barrageTentacles = 3;
    [Tooltip("Total chunks thrown.")]
    public int barrageShots = 10;
    [Tooltip("Seconds for one tentacle to dig, lift and throw. With 3 tentacles a chunk flies about every third of this.")]
    public float barrageCycle = 0.75f;
    [Tooltip("Seconds in the air. Short = fast and flat.")]
    public float barrageFlightTime = 0.55f;
    [Tooltip("How much he aims ahead of where the player is running (0 = straight at them, 1 = full lead).")]
    [Range(0f, 1.5f)] public float barrageLead = 0.8f;
    [Tooltip("Random spread around the aim (metres).")]
    public float barrageSpread = 0.4f;
    public float barrageChunkSize = 0.4f;
    [Tooltip("Damage per chunk. Barrage hits stagger the player but don't knock them down.")]
    public float barrageDamage = 10f;

    [Header("Hit Reaction")]
    [Tooltip("Plays the Hit animation (upper body) when shot, at most this often.")]
    public float hitReactCooldown = 0.35f;
    [Tooltip("How far his body jerks back from a shot (degrees). A shotgun blast jerks him further.")]
    public float flinchLean = 14f;
    [Tooltip("How fast he recovers from the jerk.")]
    public float flinchRecover = 5f;
    [Tooltip("Shots to the tentacles make him flinch this much compared to body shots.")]
    [Range(0f, 1f)] public float tentacleFlinch = 0.35f;

    [Header("Music")]
    [Tooltip("Song that plays during the fight.")]
    public AudioClip fightMusic;
    [Tooltip("Optional. A different song for phase 2 (crossfades in). Empty = the fight song keeps playing.")]
    public AudioClip phase2Music;
    [Range(0f, 1f)] public float musicVolume = 0.7f;
    public bool loopMusic = true;
    [Tooltip("Start the music as soon as the boss is active. Turn off to start it yourself with StartMusic() (from a trigger or event).")]
    public bool musicOnStart = true;
    public float musicFadeIn = 2f;
    [Tooltip("Fade out after he's beaten.")]
    public float musicFadeOut = 4f;

    [Header("Sounds (optional, built-in sounds are used if empty)")]
    public AudioClip stompSound;
    public AudioClip tentacleHitSound;
    public AudioClip tentacleBeatenSound;
    public AudioClip grabSound;
    public AudioClip slamSound;
    public AudioClip throwSound;
    public AudioClip punishSound;
    public AudioClip ripSound;
    public AudioClip debrisHitSound;
    public AudioClip bodyHitSound;
    public AudioClip transformSound;
    public AudioClip rollSound;
    public AudioClip deflateSound;
    public AudioClip lashHitSound;
    public AudioClip whipTrembleSound;
    public AudioClip whipCrackSound;
    public AudioClip anchorLandSound;
    [Range(0f, 1f)] public float volume = 1f;

    public State CurrentState => state;

    // ---------------------------------------------------------------------

    class Reacher
    {
        public int i;
        public float hp;
        public bool active = true, beaten;
        public float progress, weight;
        public Vector3 start, lane, target, bend;
        public float speed = 1f;          // multiplier on reachSpeed
        public float feintAt = -1f;       // grab time when this one lunges (feint), -1 = never
        public float aroundSide;          // not 0 = reaches around behind the player, from this side
        public readonly List<GameObject> boxes = new List<GameObject>();
    }

    private State state;
    private NavMeshAgent agent;
    private Transform head, cam;
    private PlayerHealth health;
    private PlayerKnockdown knockdown;
    private PlayerLook look;
    private CharacterController cc;
    private ControllerRumble rumble;
    private AudioSource voice;
    private ParticleSystem ichor;
    private readonly List<Reacher> reachers = new List<Reacher>();
    private readonly HashSet<int> animParams = new HashSet<int>();
    private float stateTime, attackTimer, switchTimer, repathTimer, nextGrabTime, strafe = 1f;
    private float agitationPulse, lookWeight;
    private float flinch, nextHitReact;
    private Vector3 flinchDir = Vector3.forward;
    private Transform spineBone, chestBone, headBone;
    private CapsuleCollider bodyCapsule;

    // phase 2
    private int phase = 1;            // 1 = normal, 2 = ball, 3 = beaten
    private float hp1, hp2;
    private Transform model;          // the object with the Animator (gets moved around the ball)
    private Vector3 headUpLocal;      // hips to head, in the model's own space
    private Vector3 hangDir = Vector3.down, ballCenter, groundPos, lastGround, ballVel, headStart;
    private Quaternion roll = Quaternion.identity;
    private float radiusNow, churn, chargeTime, nextRollHit, rollTravel;
    private bool charging, limp;
    enum BallMove { Windup, Charge, Spiral, Spike, BackOff, RunUp, Barrage }
    private BallMove ballMove = BallMove.Windup;
    private float spiralRadius, spiralAngle, spiralDir = 1f, shedDamageSoFar;
    private bool playerWasDown;
    private float spikeAmount, swell, nextPillarRefresh, shiverAmt;
    private bool spikeHit;
    private float recoverFor = 1.4f;
    private Vector3 knockVel;   // being shoved by a blast
    private float slowUntil, slowTo = 1f, slowLength = 0.8f;
    private bool runUpGoing;
    private readonly Dictionary<ZombieAI, float> bowled = new Dictionary<ZombieAI, float>();
    private readonly List<Vector3> segStarts = new List<Vector3>(), segEnds = new List<Vector3>();
    private readonly HashSet<ZombieAI> ghosted = new HashSet<ZombieAI>();
    private readonly HashSet<ZombieAI> overlapHits = new HashSet<ZombieAI>();
    private bool loggedBowl;
    private Vector3 retreatPoint;

    // ball tentacles doing something other than being part of the ball (throwing chunks)
    class BallArm
    {
        public int k, slot, cycle = -1;
        public float clock, blend;
        public bool thrown, done;
        public Transform chunk;
        public Vector3 dig, target, bend;
    }
    private readonly List<BallArm> ballArms = new List<BallArm>();

    private readonly List<ShedTentacle> sheds = new List<ShedTentacle>();
    private Vector3 chargeTarget;
    private Vector3[] ballDirs;
    private SphereCollider ballCollider;
    private readonly List<Transform[]> limbs = new List<Transform[]>();
    private float bodyLength = 1.7f;
    private Vector3 hubRestScale = Vector3.one;
    private float nextDeflateSplash;
    private readonly List<Rigidbody> ragdoll = new List<Rigidbody>();

    private AudioSource musicA, musicB;   // two, so songs can crossfade
    private GameObject musicObject;
    private BossMusic bossMusic;   // muffles and quietens it while a menu is open
    private Coroutine musicFade;

    public int Phase => phase;
    public Vector3 BallCenter => ballCenter;   // phase 2: middle of the tentacle ball
    public float BallRadiusNow => radiusNow;
    public float Health => phase == 1 ? hp1 : phase == 2 ? hp2 : 0f;
    public float MaxHealth => phase == 1 ? phase1Health : phase2Health;
    private Vector3 stompTarget;
    private bool stompLanded;
    private Coroutine holdRoutine;
    private Reacher holding;
    private State lastAttack = State.Circle;
    private float nextLash, nextWhip, nextAnchor, nextPunish, nextDebris, nextBarrage, nextChase, chaseSlowUntil, tooCloseTime;
    private bool chaseSwinging, chaseLanded;
    private HangingZombie heldZombie;
    private bool zombieGrabbed, zombieThrown;
    private float nextZombie, nextBarrel;
    private ExplodingBarrel heldBarrel;
    private bool barrelGrabbed, barrelThrown;
    private ZombieAI meal;
    private bool eating;
    private float hungryAt, eatClock, eatDamage, nextChew;
    private Vector3 mealRootStart, mealPivotStart, mealScale;
    private ProceduralKneel kneel;
    private readonly List<Reacher> eaters = new List<Reacher>();
    private float swingStart;

    private Reacher solo;                 // the tentacle used by the lash or the whip
    private Vector3 attackForward, aimEnd, anchorStart, anchorLand;
    private float attackSide, prevAngle, floorY;
    private bool attackHit, anchorMoving;
    private readonly List<Vector3> anchorPoints = new List<Vector3>();
    private readonly List<Reacher> punishers = new List<Reacher>();
    private float whipScale = 1f;
    private Transform held;           // what he's about to throw
    private Rigidbody heldRb;
    private bool heldIsChunk, thrown;
    private Vector3 grabPoint;

    class Thrower
    {
        public Reacher r;
        public int slot, cycle = -1;
        public float clock;
        public Transform chunk;
        public Vector3 dig;
        public bool thrown, done;
    }
    private readonly List<Thrower> throwers = new List<Thrower>();
    private int barrageFired;
    private bool lashDucked;

    static readonly int MoveXId = Animator.StringToHash("MoveX");
    static readonly int MoveZId = Animator.StringToHash("MoveZ");
    static readonly int AnimSpeedId = Animator.StringToHash("AnimSpeed");
    static readonly int HitId = Animator.StringToHash("Hit");
    static readonly int RoarId = Animator.StringToHash("Roar");
    static readonly int AttackId = Animator.StringToHash("Attack");
    static readonly int StaggerId = Animator.StringToHash("Stagger");
    static readonly int AttackIndexId = Animator.StringToHash("AttackIndex");

    // =====================================================================
    // Setup
    // =====================================================================

    // ---- restarting the fight when the player dies ----
    private static GameObject spareShelf;   // switched off, so nothing on it runs
    private GameObject spare;
    private bool resetting;

    void Awake()
    {
        // keep an untouched copy of him to restart the fight from
        if (!spareShelf)
        {
            spareShelf = new GameObject("Boss Spare (for respawns)");
            spareShelf.SetActive(false);
        }
        spare = Instantiate(gameObject, spareShelf.transform);
        spare.name = name;
    }

    void OnEnable() => PlayerDeath.Respawned += RestartFight;

    void OnDestroy()
    {
        PlayerDeath.Respawned -= RestartFight;
        if (ichor) Destroy(ichor.gameObject);
        foreach (ShedTentacle st in sheds) if (st) Destroy(st.gameObject);
    }

    // Player died and respawned: swap himself for the fresh copy, so the fight starts over from phase 1.
    // Set by BossArenaIntro: after a death the fresh copy waits (switched off) for the intro to play again.
    [System.NonSerialized] public BossArenaIntro introOwner;

    void RestartFight()
    {
        if (!spare || resetting) return;
        if (phase >= 3) return;   // already beaten: he stays dead
        resetting = true;
        StopAllCoroutines();
        heldZombie = null;
        holding = null;
        if (meal) meal = null;
        Transform t = spare.transform;
        if (introOwner)
        {
            spare.SetActive(false);                 // waits for the intro
            t.SetParent(transform.parent, false);   // same place he started
            introOwner.BossReplaced(spare.GetComponent<BossAI>());
        }
        else
        {
            t.SetParent(transform.parent, false);   // same place he started
            spare.SetActive(true);
        }
        spare = null;
        Destroy(gameObject);
    }

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.updateRotation = false;   // he turns himself, so he can face the player while walking sideways
        if (!animator) animator = GetComponentInChildren<Animator>();
        if (!tentacles) tentacles = GetComponentInChildren<TentacleSway>();
        if (!tentacles && animator) tentacles = animator.gameObject.AddComponent<TentacleSway>();

        if (!player)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p) player = p.transform;
        }
        if (player)
        {
            health = player.GetComponentInChildren<PlayerHealth>();
            knockdown = player.GetComponentInChildren<PlayerKnockdown>();
            look = player.GetComponentInChildren<PlayerLook>();
            cc = player.GetComponent<CharacterController>();
            rumble = player.GetComponentInChildren<ControllerRumble>();
            cam = look && look.cam ? look.cam.transform : (Camera.main ? Camera.main.transform : player);
        }
        else Debug.LogWarning($"BossAI '{name}': no object tagged Player found.", this);

        if (animator)
        {
            if (animator.isHuman)
            {
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                headBone = head;
                spineBone = animator.GetBoneTransform(HumanBodyBones.Spine);
                chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
                if (!chestBone) chestBone = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            }
            foreach (AnimatorControllerParameter p in animator.parameters) animParams.Add(p.nameHash);
            animator.applyRootMotion = false;   // the AI moves him; animations moving him too makes him jump around
            animator.gameObject.AddComponent<BossIKRelay>().boss = this;
            if (animator.isHuman)
            {
                kneel = animator.GetComponent<ProceduralKneel>();
                if (!kneel) kneel = animator.gameObject.AddComponent<ProceduralKneel>();
                kneel.amount = 0f;
            }
        }
        if (!head) head = transform;

        if (!GetComponent<EnforcerFootsteps>()) gameObject.AddComponent<EnforcerFootsteps>();   // heavy footsteps

        // something to shoot at and bump into
        if (!GetComponentInChildren<Collider>())
        {
            CapsuleCollider body = gameObject.AddComponent<CapsuleCollider>();
            body.height = agent.height;
            body.radius = agent.radius;
            body.center = Vector3.up * agent.height * 0.5f;
            bodyCapsule = body;
        }

        voice = gameObject.AddComponent<AudioSource>();
        voice.spatialBlend = 1f;
        voice.minDistance = 3f;
        voice.maxDistance = 35f;
        voice.rolloffMode = AudioRolloffMode.Linear;
        voice.playOnAwake = false;

        BuildIchor();
        musicA = MusicSource();
        musicB = MusicSource();
        if (musicOnStart && !introHold) StartMusic();   // an intro starts the music when he lands
        hp1 = phase1Health;
        // the fight starts: remember what the player is carrying, so a death puts them back to this
        if (Inventory.Instance && !Inventory.Instance.HasCheckpoint) Inventory.Instance.SaveCheckpoint();
        gameObject.AddComponent<BossHealthBar>().boss = this;
        hungryAt = Time.time + Random.Range(hungerTime.x, hungerTime.y);
        hp2 = phase2Health;
        if (dropOnDeath && dropOnDeath.activeSelf) dropOnDeath.SetActive(false);   // hidden until he drops it
        attackTimer = Random.Range(timeBetweenAttacks.x, timeBetweenAttacks.y);
        switchTimer = Random.Range(switchDirectionTime.x, switchDirectionTime.y);
        strafe = Random.value < 0.5f ? -1f : 1f;
        SetState(State.Circle);
    }

    void OnDisable()
    {
        PlayerDeath.Respawned -= RestartFight;
        if (resetting) return;   // being replaced: leave the player and zombies alone
        // never leave the player stuck in the air, or anything floating
        if (holding != null) ReleasePlayer(true);
        DropHeld();
        DropBarrage();
        DropZombie();
        DropBarrel();
        if (agent && agent.enabled && phase < 3 && !agent.updatePosition) { agent.Warp(transform.position); agent.updatePosition = true; }
    }

    void SetState(State s)
    {
        state = s;
        stateTime = 0f;
        if (s == State.Recover) recoverFor = 1.4f;
        if (agent && agent.isOnNavMesh) agent.isStopped = s != State.Circle && s != State.StompApproach;
    }

    // =====================================================================
    // Every frame
    // =====================================================================

    [Header("Respawn")]
    [Tooltip("Optional. Dying during the fight (before he's beaten) puts the player back here, e.g. outside the arena. Empty = the normal respawn point.")]
    public Transform respawnOutsideArena;

    [Header("Drop")]
    [Tooltip("Optional. An item (switched off in the scene) that appears by his body when he dies, e.g. the keycard.")]
    public GameObject dropOnDeath;

    [Tooltip("How far the drop item is spat out from his body, towards you (metres).")]
    public float dropSpitDistance = 2.5f;

    private bool dropped;

    void DropItem()
    {
        if (!dropOnDeath || dropped) return;
        dropped = true;
        StartCoroutine(SpitItem());
    }

    // Once he's deflated, the item bursts out of his chest in an arc and lands in front of you.
    IEnumerator SpitItem()
    {
        yield return new WaitForSeconds(0.7f);   // the body settles first
        Transform from = chestBone ? chestBone : spineBone ? spineBone : (animator && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null);
        Vector3 start = from ? from.position : transform.position + Vector3.up;

        Vector3 toward = player ? player.position - start : transform.forward;
        toward.y = 0f;
        float playerDist = toward.magnitude;
        toward = toward.sqrMagnitude > 0.01f ? toward.normalized : transform.forward;
        float dist = Mathf.Max(1f, Mathf.Min(dropSpitDistance, playerDist - 1.2f));   // never right on top of you
        Vector3 land = new Vector3(start.x, 0f, start.z) + toward * dist;
        float floorY = GroundY(new Vector3(land.x, start.y + 2f, land.z), transform.position.y);
        ShallowWater water = ShallowWater.At(new Vector3(land.x, floorY, land.z), 1f);
        land.y = water ? water.SurfaceY + 0.01f : floorY + 0.02f;   // floats on the water, so you can see it

        // burst out of him
        Splash(start, toward + Vector3.up, 35);
        PlayAt(null, "Growth/growth_burst", 0, start, 0.9f, 1.3f);

        Transform t = dropOnDeath.transform;
        Quaternion rest = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * t.rotation;   // lies the way you placed it, turned a bit
        Vector3 spinAxis = Vector3.Cross(Vector3.up, toward);
        t.position = start;
        dropOnDeath.SetActive(true);

        const float flight = 0.9f;
        float apex = 1.3f;
        for (float k = 0f; k < 1f; )
        {
            k = Mathf.Min(1f, k + Time.deltaTime / flight);
            t.position = Vector3.Lerp(start, land, k) + Vector3.up * (4f * apex * k * (1f - k));
            t.rotation = Quaternion.AngleAxis(720f * k, spinAxis) * rest;
            yield return null;
        }
        t.SetPositionAndRotation(land, rest);

        if (water) water.Splash(land, 0.5f, ShallowWater.Kind.Small, 0.9f, false);
        PlayAt(null, "Growth/gib_land_", 6, land, 0.6f, 1.4f);

    }

    // Held still with no AI while an intro plays (BossArenaIntro). Not saved, so the respawn copy fights straight away.
    [System.NonSerialized] public bool introHold;

    // The intro is over: roar, start the music, and fight.
    public void BeginFight()
    {
        introHold = false;
        if (musicOnStart) StartMusic();
        Trigger(RoarId);
        attackTimer = Mathf.Max(attackTimer, 2.5f);
    }

    void Update()
    {
        if (introHold) return;
        if (!player || !agent.isOnNavMesh) return;
        float dt = Time.deltaTime;
        stateTime += dt;

        // shoved back by an explosion, slowing to a stop
        if (knockVel.sqrMagnitude > 0.0004f)
        {
            if (agent.enabled) agent.Move(knockVel * dt);
            knockVel = Vector3.MoveTowards(knockVel, Vector3.zero, dt * 10f);
        }
        if (phase >= 2) { Phase2(dt); return; }
        RefreshPillars();

        bool playerDown = (health && health.IsDead) || (knockdown && knockdown.IsKnockedDown);

        // too close: he lashes out no matter what he was waiting for
        bool canPunish = state == State.Circle || state == State.Recover || state == State.Whip || state == State.Grab || state == State.Debris || state == State.Barrage || state == State.ZombieThrow || state == State.Eat || state == State.BarrelThrow;
        if (canPunish && !playerDown && FlatDistance() < punishRange && Time.time >= nextPunish && FreeCount() + CountActive() >= 1)
        {
            tooCloseTime += dt;
            if (tooCloseTime >= punishDelay) BeginPunish();
        }
        else tooCloseTime = 0f;

        switch (state)
        {
            case State.Circle: Circle(dt, playerDown); break;
            case State.StompApproach: StompApproach(); break;
            case State.Stomp: Stomp(); break;
            case State.Grab: Grab(dt, playerDown); break;
            case State.Holding: break;   // the hold routine runs it
            case State.Recover: if (stateTime > recoverFor) BackToCircling(); break;
            case State.Punish: Punish(dt); break;
            case State.Barrage: Barrage(dt); break;
            case State.ChaseGrab: ChaseGrab(dt, playerDown); break;
            case State.ZombieThrow: ZombieThrow(dt); break;
            case State.BarrelThrow: BarrelThrow(dt); break;
            case State.Eat: Eat(dt, playerDown); break;
            case State.Debris: Debris(dt); break;
            case State.Lash: Lash(dt); break;
            case State.Whip: Whip(dt); break;
            case State.Anchor: Anchor(dt); break;
        }

        UpdateReachers(dt);
        if (kneel) kneel.amount = Mathf.MoveTowards(kneel.amount, state == State.Eat && eating ? 1f : 0f, dt * 1.5f);
        FacePlayer(dt);
        UpdateAnimator(dt);

        // tentacles get worked up when he attacks or is hurt
        float calm = state == State.Holding ? 1f : state == State.Grab ? 0.55f : state == State.Stomp ? 0.45f : 0.15f;
        agitationPulse = Mathf.MoveTowards(agitationPulse, 0f, dt * 1.5f);
        if (tentacles) tentacles.agitation = Mathf.MoveTowards(tentacles.agitation, Mathf.Clamp01(calm + agitationPulse), dt * 1.5f);
    }

    void BackToCircling()
    {
        attackTimer = Random.Range(timeBetweenAttacks.x, timeBetweenAttacks.y);
        SetState(State.Circle);
    }

    Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    float FlatDistance() => Flat(player.position - transform.position).magnitude;
    Vector3 PlayerChest() => player.position + Vector3.up * waistHeight * 1.15f;

    void FacePlayer(float dt)
    {
        Vector3 lookAt = state == State.Eat && meal && meal.Body && meal.Body.Hips ? meal.Body.Hips.position : player.position;
        Vector3 to = Flat(lookAt - transform.position);
        if (to.sqrMagnitude < 0.01f) return;
        Quaternion want = Quaternion.LookRotation(to);
        float spd = state == State.Stomp ? turnSpeed * 0.3f : turnSpeed;   // committed once the foot is up
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, spd * dt);
    }

    void UpdateAnimator(float dt)
    {
        if (!animator) return;
        Vector3 local = transform.InverseTransformDirection(agent.isStopped ? Vector3.zero : agent.velocity);
        local.y = 0f;
        float speed = local.magnitude;
        Vector2 dir = speed > 0.01f ? new Vector2(local.x, local.z) / speed : Vector2.zero;
        float amount = Mathf.Clamp01(speed / Mathf.Max(0.1f, animWalkSpeed));
        animator.SetFloat(MoveXId, dir.x * amount, animDamp, dt);
        animator.SetFloat(MoveZId, dir.y * amount, animDamp, dt);
        if (animParams.Contains(AnimSpeedId))
            animator.SetFloat(AnimSpeedId, speed > animWalkSpeed ? Mathf.Min(speed / animWalkSpeed, maxAnimSpeed) : 1f);
    }

    void Trigger(int id)
    {
        if (animator && animParams.Contains(id)) animator.SetTrigger(id);
    }

    // =====================================================================
    // Circling
    // =====================================================================

    void Circle(float dt, bool playerDown)
    {
        agent.speed = circleSpeed;

        switchTimer -= dt;
        if (switchTimer <= 0f)
        {
            strafe = -strafe;
            switchTimer = Random.Range(switchDirectionTime.x, switchDirectionTime.y);
        }

        repathTimer -= dt;
        if (repathTimer <= 0f)
        {
            repathTimer = 0.25f;
            Vector3 fromPlayer = Flat(transform.position - player.position);
            if (fromPlayer.sqrMagnitude < 0.01f) fromPlayer = -player.forward;
            fromPlayer.Normalize();
            Vector3 around = Quaternion.Euler(0f, strafe * 30f, 0f) * fromPlayer;
            Vector3 want = player.position + around * circleDistance;
            if (NavMesh.SamplePosition(want, out NavMeshHit hit, 2f, NavMesh.AllAreas)) agent.SetDestination(hit.position);
            else { strafe = -strafe; switchTimer = Random.Range(switchDirectionTime.x, switchDirectionTime.y); }   // wall in the way, go the other way
        }

        if (playerDown) return;   // let them get up first
        attackTimer -= dt;
        if (attackTimer > 0f) return;

        if (Time.time >= hungryAt && FindMeal()) { BeginEat(); return; }
        ChooseAttack();
    }

    // Picks an attack that suits the distance, avoiding the one he just did.
    void ChooseAttack()
    {
        float d = FlatDistance();
        float now = Time.time;
        bool close = d < stompIfCloserThan;
        int free = FreeCount();

        var options = new List<State>();
        var weights = new List<float>();
        void Add(State s, float w)
        {
            if (w <= 0f) return;
            if (s == lastAttack) w *= 0.3f;
            options.Add(s);
            weights.Add(w);
        }
        Add(State.StompApproach, stompWeight * (close ? 3f : d > 9f ? 0.3f : 1f));
        if (free >= 1 && now >= nextGrabTime && !close && d <= grabRange) Add(State.Grab, grabWeight);
        if (free >= 1 && now >= nextLash && d >= 1.2f && d <= lashLength + 0.3f) Add(State.Lash, lashWeight * (close ? 2f : 1f));
        if (free >= 1 && now >= nextWhip && d >= whipMinRange && d <= whipRange) Add(State.Whip, whipWeight);
        if (free >= 2 && now >= nextAnchor && d >= anchorMinRange) Add(State.Anchor, anchorWeight);
        if (free >= 2 && now >= nextBarrage && d >= barrageMinRange) Add(State.Barrage, barrageWeight);
        if (now >= nextChase && d >= 3f && d <= chaseRange) Add(State.ChaseGrab, chaseGrabWeight);
        if (free >= 1 && now >= nextZombie && d >= 3f && NearestHangingZombie()) Add(State.ZombieThrow, zombieThrowWeight);
        if (free >= 1 && now >= nextBarrel && d >= 5f && NearestBarrel()) Add(State.BarrelThrow, barrelThrowWeight);
        if (free >= 1 && now >= nextDebris && d >= debrisMinRange) Add(State.Debris, debrisWeight);

        float total = 0f;
        foreach (float w in weights) total += w;
        float roll = Random.value * total;
        State pick = State.StompApproach;
        for (int k = 0; k < options.Count; k++)
        {
            roll -= weights[k];
            if (roll <= 0f) { pick = options[k]; break; }
        }

        lastAttack = pick;
        switch (pick)
        {
            case State.Grab: BeginGrab(); break;
            case State.Lash: BeginLash(); break;
            case State.Whip: BeginWhip(); break;
            case State.Anchor: if (!BeginAnchor()) StartStompApproach(); break;
            case State.Barrage: BeginBarrage(); break;
            case State.ChaseGrab: BeginChaseGrab(); break;
            case State.ZombieThrow: BeginZombieThrow(); break;
            case State.BarrelThrow: BeginBarrelThrow(); break;
            case State.Debris: BeginDebris(); break;
            default: StartStompApproach(); break;
        }
    }

    void StartStompApproach()
    {
        SetState(State.StompApproach);
        agent.isStopped = false;
    }

    // =====================================================================
    // Stomp
    // =====================================================================

    void StompApproach()
    {
        agent.speed = stompApproachSpeed;
        repathTimer -= Time.deltaTime;
        if (repathTimer <= 0f) { repathTimer = 0.2f; agent.SetDestination(player.position); }
        if (FlatDistance() <= stompRange) BeginStomp();
        else if (stateTime > stompGiveUpTime) BackToCircling();
    }

    void BeginStomp()
    {
        SetState(State.Stomp);
        agent.velocity = Vector3.zero;
        stompLanded = false;
        stompTarget = StompPoint();
    }

    // Where the foot comes down: under the player, but no further than he can reach.
    Vector3 StompPoint()
    {
        Vector3 off = Flat(player.position - transform.position);
        float reach = stompRange + 0.4f;
        if (off.magnitude > reach) off = off.normalized * reach;
        if (Vector3.Dot(off, transform.forward) < 0.3f) off = transform.forward * Mathf.Max(0.8f, off.magnitude);
        Vector3 p = transform.position + off;
        p.y = GroundY(p + Vector3.up, transform.position.y);
        return p;
    }

    float StompTotal => stompWindUp + stompHold + stompDrop + stompRecover;

    void Stomp()
    {
        if (stateTime < stompWindUp * 0.7f) stompTarget = StompPoint();   // follows the player until he commits
        if (!stompLanded && stateTime >= stompWindUp + stompHold + stompDrop)
        {
            stompLanded = true;
            StompImpact();
        }
        if (stateTime >= StompTotal) BackToCircling();
    }

    void StompImpact()
    {
        PlayAt(stompSound, "Enforcer/enforcer_step_", 8, stompTarget, 1f, 0.75f);

        Vector3 toPlayer = player.position - stompTarget;
        float flat = Flat(toPlayer).magnitude;
        float shake = Mathf.Clamp01(1f - flat / Mathf.Max(0.1f, stompShakeRange));
        if (shake > 0f)
        {
            if (look) look.AddShake(0.9f * shake, Flat(toPlayer), false);
            if (rumble) rumble.Shake(0.9f * shake, 0.5f * shake, 0.35f);
        }

        if (flat <= stompRadius && Mathf.Abs(toPlayer.y) < 1.2f && !(health && health.IsDead))
        {
            bool knocked = !knockdown || knockdown.TryKnockDown(transform.position, 0);
            if (knocked && health) health.TakeDamage(stompDamage);
        }
    }

    // Caught in an explosion (an exploding barrel): heavy damage, and he's staggered, dropping whatever he was doing.
    public void ExplosionHit(Vector3 center, float damage, float staggerTime)
    {
        Vector3 away = Flat(transform.position - center);
        away = away.sqrMagnitude > 0.01f ? away.normalized : -transform.forward;
        agitationPulse = 1f;

        if (phase >= 2)
        {
            // the ball reels: knocked back and dazed for a moment
            BallShot(damage, center);
            if (phase == 2 && limp)
            {
                StartWindup();
                chargeTime = -staggerTime;   // counts back up to 0 before he can move again
                knockVel = away * 4f;   // shoved back smoothly over a moment
                Splash(ballCenter, away + Vector3.up, 40);
            }
            return;
        }

        // drop everything
        if (holding != null) ReleasePlayer(false);
        DropBarrel();
        DropHeld();
        DropBarrage();
        DropZombie();
        StopEating();
        RetractAll();
        solo = null;
        punishers.Clear();

        // reel back from the blast
        nextHitReact = 0f;
        React(away, 100f, 1f);
        flinch = 1.5f;
        Trigger(animParams.Contains(StaggerId) ? StaggerId : HitId);
        knockVel = away * 3f;   // shoved back smoothly over a moment, not teleported
        Damage(damage);
        if (phase != 1) return;   // that blast finished phase 1
        SetState(State.Recover);
        recoverFor = staggerTime;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
    }

    // Called from the Animator object (BossIKRelay).
    public void OnIK(int layer)
    {
        if (layer != 0 || !animator) return;

        // always keep his head on the player
        lookWeight = Mathf.MoveTowards(lookWeight, player ? 0.8f : 0f, Time.deltaTime * 2f);
        if (player && cam)
        {
            animator.SetLookAtWeight(lookWeight, 0.2f, 0.9f, 0f, 0.6f);
            bool atMeal = state == State.Eat && eating && meal && meal.Body && meal.Body.Hips;
            animator.SetLookAtPosition(atMeal ? meal.Body.Hips.position : cam.position);
        }

        if (state != State.Stomp) return;
        AvatarIKGoal goal = stompWithRightFoot ? AvatarIKGoal.RightFoot : AvatarIKGoal.LeftFoot;
        Vector3 foot = animator.GetIKPosition(goal);
        float sole = stompWithRightFoot ? animator.rightFeetBottomHeight : animator.leftFeetBottomHeight;
        Vector3 ground = stompTarget + Vector3.up * sole;
        Vector3 raised = Vector3.Lerp(foot, ground, 0.55f) + Vector3.up * stompLift;

        float t = stateTime, w;
        Vector3 pos;
        if (t < stompWindUp)
        {
            float e = Smooth(t / stompWindUp);
            pos = Vector3.Lerp(foot, raised, e);
            w = e;
        }
        else if (t < stompWindUp + stompHold) { pos = raised; w = 1f; }
        else if (t < stompWindUp + stompHold + stompDrop)
        {
            float e = (t - stompWindUp - stompHold) / stompDrop;
            pos = Vector3.Lerp(raised, ground, e * e);   // speeds up as it falls
            w = 1f;
        }
        else
        {
            float e = (t - stompWindUp - stompHold - stompDrop) / Mathf.Max(0.01f, stompRecover);
            pos = ground;
            w = 1f - Smooth(Mathf.Clamp01((e - 0.4f) / 0.6f));   // stays planted a moment, then eases back
        }

        animator.SetIKPositionWeight(goal, w);
        animator.SetIKPosition(goal, pos);
        animator.SetIKRotationWeight(goal, w * 0.6f);
        animator.SetIKRotation(goal, Quaternion.LookRotation(transform.forward, Vector3.up));
    }

    // =====================================================================
    // Tentacle grab
    // =====================================================================

    void BeginGrab() => BeginGrab(1f);

    void BeginGrab(float speedMul)
    {
        SetState(State.Grab);
        nextGrabTime = Time.time + attackCooldown;
        agent.velocity = Vector3.zero;
        Trigger(RoarId);

        // pick a few different tentacles
        var pool = new List<int>();
        for (int k = 0; k < tentacles.Count; k++) if (!Busy(k)) pool.Add(k);
        int count = Mathf.Min(grabTentacles, pool.Count);
        Vector3 right = transform.right, up = Vector3.up;
        var picks = new List<Reacher>();
        for (int k = 0; k < count; k++)
        {
            int pick = Random.Range(0, pool.Count);
            int i = pool[pick];
            pool.RemoveAt(pick);

            // fan them out: each gets its own lane, left to right, high and low
            float across = count > 1 ? Mathf.Lerp(-1f, 1f, k / (float)(count - 1)) : 0f;
            float height = (k % 2 == 0 ? 0.6f : -0.2f) + Random.Range(-0.2f, 0.2f);
            var r = new Reacher
            {
                i = i,
                hp = tentacleHealth,
                start = tentacles.TipPosition(i),
                lane = right * across * spread + up * height * spread * 0.6f,
                progress = -Random.Range(0f, 0.6f),   // not all at once
            };
            r.target = r.start;
            r.speed = speedMul;
            r.boxes.Add(MakeHitbox(tentacles.TipBone(i), r.i, true));
            r.boxes.Add(MakeHitbox(tentacles.MidBone(i), r.i, false));
            reachers.Add(r);
            picks.Add(r);
        }
        if (count == 0) { BackToCircling(); return; }

        // tricks: one may lunge partway through, one may swing around behind the player
        if (picks.Count >= 2 && Random.value < feintChance)
        {
            Reacher f = picks[Random.Range(0, picks.Count)];
            f.feintAt = Random.Range(1.2f, 3f) / Mathf.Max(0.5f, speedMul);
            picks.Remove(f);
        }
        if (picks.Count >= 2 && Random.value < reachAroundChance)
        {
            Reacher a = picks[Random.Range(0, picks.Count)];
            a.aroundSide = Random.value < 0.5f ? -1f : 1f;
            a.speed *= 1.25f;   // longer path, so it moves a bit faster
        }
    }

    bool Busy(int i)
    {
        foreach (Reacher r in reachers) if (r.i == i) return true;
        return false;
    }

    void Grab(float dt, bool playerDown)
    {
        Vector3 chest = PlayerChest();
        int alive = 0;
        foreach (Reacher r in reachers)
        {
            if (!r.active || r.beaten) continue;
            alive++;
            r.weight = Mathf.MoveTowards(r.weight, 1f, dt * 2f);

            // the feint: crawls like the others, then suddenly lunges
            float spd = r.speed;
            if (r.feintAt >= 0f && stateTime >= r.feintAt && stateTime < r.feintAt + feintLength)
            {
                if (r.feintAt > 0f && stateTime - dt < r.feintAt)
                {
                    PlayAt(whipTrembleSound, "Growth/growth_throb", 0, tentacles.TipPosition(r.i), 0.6f, 1.8f);
                    agitationPulse = 1f;
                }
                // a short burst, easing in and out
                float e = (stateTime - r.feintAt) / Mathf.Max(0.05f, feintLength);
                spd *= Mathf.Lerp(1f, feintBoost, Mathf.Sin(e * Mathf.PI));
            }
            r.progress += reachSpeed * spd * dt;

            Vector3 toPlayer = Flat(chest - r.start);
            Vector3 dirIn = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : transform.forward;
            float f;
            if (r.aroundSide != 0f)
            {
                // swings wide past the player's side and comes in from behind
                Vector3 side = Vector3.Cross(Vector3.up, dirIn) * r.aroundSide;
                Vector3 c1 = Vector3.Lerp(r.start, chest, 0.35f) + side * reachAroundWidth;
                Vector3 c2 = chest + dirIn * reachAroundWidth * 0.9f + side * reachAroundWidth * 0.5f;
                float length = Vector3.Distance(r.start, c1) + Vector3.Distance(c1, c2) + Vector3.Distance(c2, chest);
                if (r.progress > length) r.progress = length;
                f = Mathf.Clamp01(r.progress / Mathf.Max(0.1f, length));
                r.target = Cubic(r.start, c1, c2, chest, f);
                r.bend = side * reachAroundWidth * 0.8f;
            }
            else
            {
                // creep along a curve that comes in from the tentacle's own lane
                // never runs ahead of the path, so if the player backs off the tips keep creeping after them
                float length = Vector3.Distance(r.start, chest) * 1.15f;
                if (r.progress > length) r.progress = length;
                f = Mathf.Clamp01(r.progress / Mathf.Max(0.1f, length));
                Vector3 mid = Vector3.Lerp(r.start, chest, 0.5f) + r.lane;
                r.target = Bezier(r.start, mid, chest, f);
                r.bend = r.lane * (0.7f - 0.4f * f);
            }

            if (!playerDown && f > 0.5f && (tentacles.TipPosition(r.i) - chest).sqrMagnitude < grabRadius * grabRadius)
            {
                StartHold(r);
                return;
            }
        }

        if (alive == 0)   // every tentacle beaten back
        {
            Trigger(HitId);
            agitationPulse = 1f;
            nextGrabTime = Time.time + grabCooldown;
            RetractAll();
            SetState(State.Recover);
        }
        else if ((grabGiveUpTime > 0f && stateTime > grabGiveUpTime) || (health && health.IsDead))
        {
            nextGrabTime = Time.time + grabCooldown * 0.5f;
            RetractAll();
            BackToCircling();
        }
    }

    void RetractAll()
    {
        foreach (Reacher r in reachers) r.active = false;
    }

    // Moves every tentacle that's reaching (or pulling back) and cleans up when they're home.
    void UpdateReachers(float dt)
    {
        if (!tentacles) return;
        for (int k = reachers.Count - 1; k >= 0; k--)
        {
            Reacher r = reachers[k];
            if (r != holding && (!r.active || r.beaten))
            {
                // pull back; beaten ones flail back fast
                r.weight = Mathf.MoveTowards(r.weight, 0f, dt * (r.beaten ? 1.6f : 1f));
                foreach (GameObject b in r.boxes) if (b) Destroy(b);
                r.boxes.Clear();
                if (r.weight <= 0f)
                {
                    tentacles.SetReach(r.i, 0f, r.target, Vector3.zero);
                    reachers.RemoveAt(k);
                    continue;
                }
            }
            tentacles.SetReach(r.i, r.weight, r.target, r.bend);
        }
    }

    GameObject MakeHitbox(Transform bone, int index, bool tip)
    {
        var go = new GameObject("Tentacle Hitbox");
        go.transform.SetParent(bone, false);
        go.layer = 0;   // Default, so bullets hit it
        float scale = Mathf.Max(0.0001f, bone.lossyScale.x);
        SphereCollider s = go.AddComponent<SphereCollider>();
        s.radius = hitboxSize / scale;
        if (tip) s.center = bone.InverseTransformPoint(tentacles.TipPosition(index)) * 0.5f;
        BossTentacleHitbox hb = go.AddComponent<BossTentacleHitbox>();
        hb.boss = this;
        hb.tentacle = index;
        return go;
    }

    // Called by BossTentacleHitbox.
    // Shot in the body (any collider on him that isn't a tentacle hitbox).
    public void OnShot(RaycastHit hit, Vector3 direction, float damage)
    {
        Splash(hit.point, hit.normal, 14);
        PlayAt(bodyHitSound, "Growth/gib_land_", 6, hit.point, 0.7f, 0.8f);
        if (phase >= 2) { BallShot(damage, hit.point); return; }
        React(direction, damage, 1f);
        if (state == State.ChaseGrab) chaseSlowUntil = Time.time + chaseShotSlowTime;
        Damage(damage);
    }

    void Damage(float amount)
    {
        if (phase != 1 || amount <= 0f) return;
        if (state == State.Eat && eating)
        {
            amount *= eatDamageMultiplier;
            eatDamage += amount;
        }
        hp1 -= amount;
        if (hp1 <= 0f) StartPhase2();
    }

    // The hit reaction: the upper-body Hit animation, plus a jerk away from the shot.
    void React(Vector3 dir, float damage, float scale)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f) flinchDir = dir.normalized;
        // pistol shot (25) = a solid jerk; shotgun pellets add up into a big one
        flinch = Mathf.Min(1.5f, flinch + Mathf.Clamp01(damage / 25f) * 0.7f * scale);
        agitationPulse = Mathf.Min(1f, agitationPulse + 0.3f * scale);
        if (Time.time >= nextHitReact && scale >= 0.5f)
        {
            nextHitReact = Time.time + hitReactCooldown;
            Trigger(HitId);
        }
    }

    // After the Animator: bend the spine, chest and head back from the last shot.
    void LateUpdate()
    {
        if (phase >= 2) { PoseBody(Time.deltaTime); return; }
        if (flinch <= 0.001f) return;
        flinch = Mathf.MoveTowards(flinch, 0f, Time.deltaTime * flinchRecover * Mathf.Max(0.3f, flinch));
        Vector3 axis = Vector3.Cross(Vector3.up, flinchDir);
        if (axis.sqrMagnitude < 0.0001f) return;
        float angle = flinchLean * Mathf.Min(1.5f, flinch);
        Bend(spineBone, axis, angle * 0.3f);
        Bend(chestBone, axis, angle * 0.4f);
        Bend(headBone, axis, angle * 0.6f);
    }

    static void Bend(Transform bone, Vector3 axis, float degrees)
    {
        if (bone) bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
    }

    public void TentacleShot(int index, Vector3 point, Vector3 normal, Vector3 dir, float damage)
    {
        Splash(point, normal, 18);
        if (phase >= 2) { BallShot(damage, point); return; }
        React(dir, damage, tentacleFlinch);
        if (state == State.ChaseGrab) chaseSlowUntil = Time.time + chaseShotSlowTime;
        Damage(damage * tentacleDamageShare);
        if (phase != 1) return;
        agitationPulse = Mathf.Min(1f, agitationPulse + 0.4f);
        foreach (Reacher r in reachers)
        {
            if (r.i != index || !r.active || r.beaten) continue;
            r.hp -= damage;
            r.progress -= hitPushBack;   // knocked back a bit
            PlayAt(tentacleHitSound, "Growth/gib_land_", 6, point, 0.8f, 1f);
            if (r.hp <= 0f)
            {
                r.beaten = true;
                Splash(point, normal, 45);
                PlayAt(tentacleBeatenSound, "Growth/growth_burst", 0, point, 0.7f, 1.2f);
                nextHitReact = 0f;
                React(dir, 40f, 1f);
            }
            return;
        }
    }

    // =====================================================================
    // Shared bits for the tentacle attacks
    // =====================================================================

    int FreeCount()
    {
        if (!tentacles) return 0;
        int n = 0;
        for (int k = 0; k < tentacles.Count; k++) if (!Busy(k)) n++;
        return n;
    }

    // Takes a tentacle that isn't doing anything. Returns null if none are free.
    Reacher Claim()
    {
        var pool = new List<int>();
        for (int k = 0; k < tentacles.Count; k++) if (!Busy(k)) pool.Add(k);
        if (pool.Count == 0) return null;
        int i = pool[Random.Range(0, pool.Count)];
        var r = new Reacher { i = i, hp = tentacleHealth };
        r.target = tentacles.TipPosition(i);
        reachers.Add(r);
        return r;
    }

    Vector3 HeadPos() => head ? head.position : transform.position + Vector3.up * agent.height;

    // Hits the player with a knockdown, if they're not already down.
    void HitPlayer(float damage, Vector3 from, float shake)
    {
        if (!player || (health && health.IsDead)) return;
        bool knocked = !knockdown || knockdown.TryKnockDown(from, -1);
        if (knocked && health) health.TakeDamage(damage);
        if (look) look.AddShake(shake, Flat(player.position - from), false);
        if (rumble) rumble.Shake(0.9f * shake, 0.6f * shake, 0.35f);
    }

    void ShakeNear(Vector3 at, float range, float strength)
    {
        float d = Vector3.Distance(player.position, at);
        float s = Mathf.Clamp01(1f - d / Mathf.Max(0.1f, range)) * strength;
        if (s <= 0f) return;
        if (look) look.AddTremor(s);   // feel it, but don't stumble
        if (rumble) rumble.Shake(0.8f * s, 0.4f * s, 0.3f);
    }

    // =====================================================================
    // Debris throw: rips up the floor (or grabs something loose) and hurls it
    // =====================================================================

    void BeginDebris()
    {
        solo = Claim();
        if (solo == null) { StartStompApproach(); return; }
        SetState(State.Debris);
        nextDebris = Time.time + attackCooldown;
        agent.velocity = Vector3.zero;
        thrown = false;
        held = null;
        heldRb = null;

        // anything loose and light enough nearby?
        Rigidbody best = null;
        float bestD = float.MaxValue;
        foreach (Collider c in Physics.OverlapSphere(transform.position, debrisSearchRadius, ~0, QueryTriggerInteraction.Ignore))
        {
            Rigidbody rb = c.attachedRigidbody;
            if (!rb || rb.isKinematic || rb.mass > debrisMaxMass || Mine(c) || rb.GetComponent<BossDebris>()) continue;
            float size = c.bounds.size.magnitude;
            if (size > 2.5f || size < debrisMinSize) continue;
            if (rb.GetComponentInParent<ItemPickup>() || rb.GetComponentInChildren<ItemPickup>()) continue;   // never throw the player's items
            string n = rb.name;
            if (n.Contains("Shell") || n.Contains("Casing") || n.Contains("Magazine") || n.Contains("Debris Piece") || n.Contains("Gib")) continue;
            float d = Vector3.Distance(transform.position, rb.position);
            if (d < bestD) { bestD = d; best = rb; }
        }
        if (best && Random.value < 0.75f)
        {
            heldRb = best;
            heldIsChunk = false;
            grabPoint = best.position;
        }
        else
        {
            heldIsChunk = true;
            Vector3 p = Flat(transform.position) + transform.forward * 1.6f + transform.right * Random.Range(-0.8f, 0.8f);
            p.y = GroundY(p + Vector3.up * 1.5f, transform.position.y);
            grabPoint = p;
        }
    }

    void Debris(float dt)
    {
        Reacher r = solo;
        float t = stateTime;
        r.weight = Mathf.MoveTowards(r.weight, 1f, dt * 2.5f);
        Vector3 fwd = Flat(player.position - transform.position).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
        Vector3 liftPoint = UnderRoof(HeadPos() + Vector3.up * 1.8f - fwd * 0.8f);

        if (t < debrisReachTime)
        {
            if (heldRb) grabPoint = heldRb.position;   // it might be rolling
            r.target = Vector3.Lerp(tentacles.TipPosition(r.i), grabPoint + (heldIsChunk ? Vector3.down * 0.15f : Vector3.zero), Smooth(t / debrisReachTime));
            r.bend = Vector3.up * 0.6f;
            return;
        }

        if (!held && !thrown)
        {
            if (heldIsChunk) held = MakeChunk(grabPoint);
            else if (heldRb) { held = heldRb.transform; heldRb.isKinematic = true; }
            if (!held) { r.active = false; solo = null; BackToCircling(); return; }
            heldRb = held.GetComponent<Rigidbody>();
            foreach (Collider mine in GetComponentsInChildren<Collider>())
                foreach (Collider c in held.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(mine, c);
            PlayAt(ripSound, "Enforcer/enforcer_step_", 8, grabPoint, 1f, heldIsChunk ? 0.7f : 1.1f);
            if (heldIsChunk) { Splash(grabPoint + Vector3.up * 0.1f, Vector3.up, 25); ShakeNear(grabPoint, 6f, 0.3f); }
        }

        float lift = (t - debrisReachTime) / debrisLiftTime;
        if (lift < 1f)
        {
            // raise it overhead, shaking it before the throw
            r.target = Vector3.Lerp(grabPoint, liftPoint, Smooth(lift)) + (lift > 0.6f ? Random.insideUnitSphere * 0.06f : Vector3.zero);
            r.bend = Vector3.up * 0.4f;
            if (held) held.position = tentacles.TipPosition(r.i);
            return;
        }

        if (!thrown)
        {
            thrown = true;
            if (held)
            {
                // aim a little ahead of where the player is going
                Vector3 vel = cc ? cc.velocity : Vector3.zero;
                vel.y = 0f;
                float T = Mathf.Max(0.3f, debrisFlightTime);
                Vector3 aim = player.position + Vector3.up * 1f + vel * T * 0.6f;
                Vector3 from = held.position;
                Renderer hr = held.GetComponentInChildren<Renderer>();
                float size = hr ? hr.bounds.extents.magnitude : 0.5f;
                Vector3 launch = ThrowVelocity(from, aim, ref T, out Vector3 curve, size);

                BossDebris d = held.GetComponent<BossDebris>();
                if (!d) d = held.gameObject.AddComponent<BossDebris>();
                d.boss = this;
                d.player = player;
                d.isChunk = heldIsChunk;
                d.damage = debrisDamage;
                d.knocksDown = true;
                d.Launch(launch, curve, T);
                PlayAt(throwSound, "Growth/growth_inject", 0, from, 0.6f, 0.7f);
            }
            held = null;
            heldRb = null;
        }

        // follow through, then pull back
        float after = t - debrisReachTime - debrisLiftTime;
        r.target = Vector3.Lerp(liftPoint, HeadPos() + fwd * 2.5f, Smooth(after / 0.2f));
        if (after > 0.25f) r.active = false;
        if (after > 0.8f) { solo = null; BackToCircling(); }
    }

    // Lets go of whatever he was about to throw (interrupted).
    void DropHeld()
    {
        if (held)
        {
            Rigidbody rb = held.GetComponent<Rigidbody>();
            if (rb) rb.isKinematic = false;
        }
        held = null;
        heldRb = null;
        thrown = true;
    }

    Transform MakeChunk(Vector3 at) => MakeChunk(at, chunkSize);

    Transform MakeChunk(Vector3 at, float chunkSize)
    {
        // a lump of the floor, using the floor's own material
        Material floorMat = null;
        foreach (RaycastHit h in Physics.RaycastAll(at + Vector3.up * 1f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (Mine(h.collider)) continue;
            Renderer rend = h.collider.GetComponent<Renderer>();
            if (rend) { floorMat = rend.sharedMaterial; break; }
        }
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Floor Chunk";
        go.transform.position = at + Vector3.up * chunkSize * 0.3f;
        go.transform.rotation = Random.rotation;
        go.transform.localScale = new Vector3(chunkSize, chunkSize * 0.6f, chunkSize * Random.Range(0.8f, 1.2f));
        if (floorMat) go.GetComponent<Renderer>().sharedMaterial = floorMat;
        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = 30f;
        rb.isKinematic = true;
        return go.transform;
    }

    // Called by BossDebris.
    public void DebrisHitPlayer(BossDebris d)
    {
        PlayAt(debrisHitSound, "Enforcer/enforcer_step_", 8, d.transform.position, 1f, 1f);
        if (d.knocksDown) { HitPlayer(d.damage, d.transform.position, 1.2f); return; }
        // barrage hits: hurt and stagger (slowed for a moment) but stay standing
        if (health && !health.IsDead) health.TakeDamage(d.damage);
        if (look) look.AddShake(0.8f, Flat(player.position - d.transform.position), true);
        if (rumble) rumble.Shake(0.7f, 0.5f, 0.25f);
    }

    public void DebrisLanded(BossDebris d)
    {
        PlayAt(debrisHitSound, "Enforcer/enforcer_step_", 8, d.transform.position, 0.8f, 1.2f);
        ShakeNear(d.transform.position, 5f, 0.3f);
    }

    public void DebrisShot(BossDebris d)
    {
        PlayAt(debrisHitSound, "Enforcer/enforcer_step_", 8, d.transform.position, 0.8f, 1.5f);
    }

    // =====================================================================
    // Debris barrage: several tentacles dig up chunks and fire them one after another
    // =====================================================================

    void BeginBarrage()
    {
        throwers.Clear();
        int n = Mathf.Max(1, barrageTentacles);
        for (int k = 0; k < n; k++)
        {
            Reacher r = Claim();
            if (r == null) break;
            // staggered so the throws come in a steady stream
            throwers.Add(new Thrower { r = r, slot = k, clock = -0.4f - k * barrageCycle / n });
        }
        if (throwers.Count == 0) { StartStompApproach(); return; }
        SetState(State.Barrage);
        nextBarrage = Time.time + attackCooldown;
        agent.velocity = Vector3.zero;
        barrageFired = 0;
        Trigger(RoarId);
    }

    void Barrage(float dt)
    {
        Vector3 headPos = HeadPos();
        Vector3 fwd = Flat(player.position - transform.position).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
        Vector3 side = Vector3.Cross(Vector3.up, fwd);
        float cycle = Mathf.Max(0.3f, barrageCycle);
        float digT = cycle * 0.4f, liftT = cycle * 0.35f;
        int n = throwers.Count;
        bool allDone = true;

        foreach (Thrower th in throwers)
        {
            Reacher r = th.r;
            if (th.done) continue;
            allDone = false;
            th.clock += dt;
            r.weight = Mathf.MoveTowards(r.weight, 1f, dt * 4f);
            float across = n > 1 ? Mathf.Lerp(-1f, 1f, th.slot / (float)(n - 1)) : 0f;
            Vector3 liftPoint = UnderRoof(headPos + Vector3.up * 1.4f + side * across * 1.1f - fwd * 0.4f);
            r.bend = Vector3.up * 0.4f + side * across * 0.5f;

            if (th.clock < 0f) { r.target = liftPoint; continue; }   // waiting for its turn

            int c = Mathf.FloorToInt(th.clock / cycle);
            float local = th.clock - c * cycle;
            if (c != th.cycle)
            {
                // a new round: out of shots means this one is finished
                if (barrageFired >= barrageShots)
                {
                    th.done = true;
                    r.active = false;
                    continue;
                }
                th.cycle = c;
                th.thrown = false;
                th.chunk = null;
                Vector3 p = Flat(transform.position) + Quaternion.Euler(0f, Random.Range(-70f, 70f), 0f) * fwd * Random.Range(1.2f, 2f)
                          + side * across * 0.6f;
                p.y = GroundY(p + Vector3.up * 1.5f, transform.position.y);
                th.dig = p;
            }

            if (local < digT)
            {
                // stab down into the floor
                r.target = Vector3.Lerp(liftPoint, th.dig + Vector3.down * 0.1f, Smooth(local / digT));
            }
            else if (local < digT + liftT)
            {
                if (!th.chunk && !th.thrown)
                {
                    th.chunk = MakeChunk(th.dig, barrageChunkSize * Random.Range(0.8f, 1.2f));
                    foreach (Collider mine in GetComponentsInChildren<Collider>())
                        foreach (Collider col in th.chunk.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(mine, col);
                    Splash(th.dig + Vector3.up * 0.1f, Vector3.up, 10);
                    PlayAt(ripSound, "Enforcer/enforcer_step_", 8, th.dig, 0.7f, 0.9f);
                }
                r.target = Vector3.Lerp(th.dig, liftPoint, Smooth((local - digT) / liftT));
                if (th.chunk) th.chunk.position = tentacles.TipPosition(r.i);
            }
            else
            {
                if (!th.thrown)
                {
                    th.thrown = true;
                    if (th.chunk) Fling(th.chunk);
                    th.chunk = null;
                    barrageFired++;
                }
                // snap forward with the throw, then back up
                float e = (local - digT - liftT) / Mathf.Max(0.01f, cycle - digT - liftT);
                r.target = Vector3.Lerp(headPos + fwd * 2.5f + Vector3.up * 0.5f, liftPoint, Smooth(e));
            }
        }

        if (allDone || (health && health.IsDead))
        {
            DropBarrage();
            foreach (Thrower th in throwers) th.r.active = false;
            throwers.Clear();
            BackToCircling();
        }
    }

    // Throws a chunk at where the player is heading.
    void Fling(Transform chunk)
    {
        Vector3 vel = cc ? cc.velocity : Vector3.zero;
        vel.y = 0f;
        float T = Mathf.Max(0.2f, barrageFlightTime);
        Vector3 aim = player.position + Vector3.up * 1f + vel * T * barrageLead + Flat(Random.insideUnitSphere) * barrageSpread;
        Vector3 from = chunk.position;
        Vector3 launch = ThrowVelocity(from, aim, ref T, out Vector3 curve);
        BossDebris d = chunk.gameObject.AddComponent<BossDebris>();
        d.boss = this;
        d.player = player;
        d.isChunk = true;
        d.damage = barrageDamage;
        d.knocksDown = false;
        d.hitRadius = 0.6f;
        d.Launch(launch, curve, T);
        PlayAt(throwSound, "Growth/growth_inject", 0, from, 0.4f, 1.2f);
    }

    // Launch velocity that lands on 'aim' after T seconds. If a pillar is in the way, the throw
    // gets a sideways curve (returned as an extra acceleration) that bends it around the pillar.
    Vector3 ThrowVelocity(Vector3 from, Vector3 aim, ref float T, out Vector3 curve) => ThrowVelocity(from, aim, ref T, out curve, 0.3f);

    // size: how far the thing sticks out from its middle, so its top stays clear of the ceiling too.
    Vector3 ThrowVelocity(Vector3 from, Vector3 aim, ref float T, out Vector3 curve, float size)
    {
        curve = Vector3.zero;
        Vector3 g = Physics.gravity;
        Vector3 P = aim - from;

        // keep the arc under the ceiling: a quicker, flatter throw if the high one would hit it
        float roof = Mathf.Min(RoofY(from), Mathf.Min(RoofY(Vector3.Lerp(from, aim, 0.5f)), RoofY(aim))) - 0.3f - Mathf.Max(0f, size);
        float gMag = Mathf.Max(0.1f, -g.y);
        for (int k = 0; k < 10; k++)
        {
            float vy = P.y / T + 0.5f * gMag * T;
            float apex = from.y + (vy > 0f ? vy * vy / (2f * gMag) : 0f);
            if (apex <= roof || T <= 0.25f) break;
            T = Mathf.Max(0.25f, T * 0.85f);
        }
        if (PillarInWay(from, aim, out Vector3 detour))
        {
            // the path passes the detour point halfway through the flight
            Vector3 D = detour - from;
            Vector3 A = 8f * (P * 0.5f - D) / (T * T);
            curve = new Vector3(A.x, 0f, A.z);   // sideways only; gravity still does the arc
        }
        Vector3 total = g + curve;
        return (P - 0.5f * total * T * T) / T;
    }

    // Height of the ceiling above a spot (cast up from just over the floor, so it works under low ceilings too).
    float RoofY(Vector3 p)
    {
        float floor = GroundY(p + Vector3.up * 0.5f, p.y - 1f);
        Vector3 start = new Vector3(p.x, floor + 0.5f, p.z);
        float best = start.y + 100f;
        foreach (RaycastHit h in Physics.RaycastAll(start, Vector3.up, 100f, ~0, QueryTriggerInteraction.Ignore))
        {
            // only real ceilings: not whatever he's holding up (a chunk, a barrel, a zombie) or anything else that moves
            if (Mine(h.collider) || h.rigidbody) continue;
            if (h.collider.GetComponentInParent<ZombieAI>() || h.collider.GetComponentInParent<ExplodingBarrel>()
                || h.collider.GetComponentInParent<BossDebris>()) continue;
            if (h.point.y < best) best = h.point.y;
        }
        return best;
    }

    // Keeps a point (where he holds something up before throwing) clear of the ceiling.
    Vector3 UnderRoof(Vector3 p, float clearance = 0.7f)
    {
        p.y = Mathf.Min(p.y, RoofY(p) - clearance);
        return p;
    }

    // Is a standing pillar between the two points (seen from above)? If so, a point beside it to aim past.
    bool PillarInWay(Vector3 a, Vector3 b, out Vector3 detour)
    {
        detour = default;
        Vector3 flat = Flat(b - a);
        float len = flat.magnitude;
        if (len < 0.5f) return false;
        Vector3 dir = flat / len;
        float best = float.MaxValue;
        BossPillar hit = null;
        foreach (BossPillar p in BossPillar.All)
        {
            if (!p || p.IsBroken || !p.Col) continue;
            Bounds bb = p.Col.bounds;
            bb.Expand(new Vector3(1.2f, 0f, 1.2f));   // keep a bit of room
            var ray = new Ray(new Vector3(a.x, bb.center.y, a.z), dir);
            if (bb.Contains(ray.origin)) continue;
            if (bb.IntersectRay(ray, out float at) && at < len && at < best) { best = at; hit = p; }
        }
        if (!hit) return false;
        Bounds hb = hit.Col.bounds;
        Vector3 c = new Vector3(hb.center.x, 0f, hb.center.z);
        Vector3 a2 = new Vector3(a.x, 0f, a.z);
        float t = Mathf.Clamp01(Vector3.Dot(c - a2, dir) / len);
        Vector3 onLine = a2 + dir * len * t;
        Vector3 side = onLine - c;
        if (side.sqrMagnitude < 0.0001f) side = Vector3.Cross(Vector3.up, dir) * (Random.value < 0.5f ? 1f : -1f);
        float radius = Mathf.Max(hb.extents.x, hb.extents.z) + 1f;
        detour = c + side.normalized * radius;
        detour.y = Mathf.Lerp(a.y, b.y, 0.5f);
        return true;
    }

    // Drops any chunk still held (interrupted).
    void DropBarrage()
    {
        foreach (Thrower th in throwers)
        {
            if (!th.chunk) continue;
            Rigidbody rb = th.chunk.GetComponent<Rigidbody>();
            if (rb) rb.isKinematic = false;
            th.chunk = null;
        }
    }

    // =====================================================================
    // Chase grab: runs at the player with tentacles grasping out ahead of him
    // =====================================================================

    void BeginChaseGrab()
    {
        SetState(State.ChaseGrab);
        agent.isStopped = false;
        nextChase = Time.time + attackCooldown;
        repathTimer = 0f;
        chaseSwinging = false;
        chaseLanded = false;
        agitationPulse = 1f;   // no roar: he just goes
    }

    void ChaseGrab(float dt, bool playerDown)
    {
        if (!chaseSwinging)
        {
            // shots slow him a little, but he keeps coming
            float slow = Time.time < chaseSlowUntil ? chaseShotSlow : 1f;
            agent.isStopped = false;
            agent.speed = chaseSpeed * slow;
            agent.acceleration = 12f;
            repathTimer -= dt;
            if (repathTimer <= 0f) { repathTimer = 0.15f; agent.SetDestination(player.position); }
            agitationPulse = Mathf.Max(agitationPulse, 0.6f);

            if (!playerDown && FlatDistance() <= chaseAttackRange)
            {
                // close enough: swing
                chaseSwinging = true;
                swingStart = stateTime;
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
                if (animator && animParams.Contains(AttackIndexId)) animator.SetInteger(AttackIndexId, 0);
                Trigger(AttackId);
            }
            else if (stateTime > chaseDuration || playerDown || (health && health.IsDead))
            {
                // out of breath: gives up
                agent.isStopped = true;
                SetState(State.Recover);
            }
            return;
        }

        float t = stateTime - swingStart;
        if (!chaseLanded && t >= chaseHitTime)
        {
            chaseLanded = true;
            // too late to get away once he's started the swing: it always lands
            if (!(health && health.IsDead))
            {
                PlayAt(lashHitSound, "Enforcer/enforcer_step_", 8, player.position, 1f, 1.1f);
                HitPlayer(chaseDamage, transform.position, 1.2f);
            }
        }
        if (t >= chaseSwingTime) BackToCircling();
    }

    // =====================================================================
    // Eating: when he's hungry he kneels over a dead zombie and tears into it
    // =====================================================================

    bool FindMeal()
    {
        meal = null;
        float best = eatSearchRange;
        foreach (ZombieAI z in ZombieAI.All)
        {
            if (!z || !z.IsCorpse || !z.Body || !z.Body.Hips) continue;
            float d = Vector3.Distance(transform.position, z.Body.Hips.position);
            if (d < best) { best = d; meal = z; }
        }
        return meal;
    }

    void BeginEat()
    {
        SetState(State.Eat);
        agent.isStopped = false;
        eating = false;
        eatClock = eatDamage = 0f;
        repathTimer = 0f;
        meal.MarkEaten();   // it won't get back up now
    }

    void Eat(float dt, bool playerDown)
    {
        if (!meal || !meal.Body || !meal.Body.Hips) { StopEating(); BackToCircling(); return; }
        Vector3 hips = meal.Body.Hips.position;

        if (!eating)
        {
            // walk over to it
            agent.speed = circleSpeed * 1.4f;
            repathTimer -= dt;
            if (repathTimer <= 0f) { repathTimer = 0.3f; agent.SetDestination(hips); }
            if (Flat(hips - transform.position).magnitude <= 1.6f)
            {
                eating = true;
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
                // hold the body still so it can be drawn in
                meal.Body.Freeze();
                mealRootStart = meal.transform.position;
                mealPivotStart = hips;
                mealScale = meal.transform.localScale;
                eaters.Clear();
                for (int k = 0; k < Mathf.Max(1, eatTentacles); k++)
                {
                    Reacher r = Claim();
                    if (r == null) break;
                    eaters.Add(r);
                }
            }
            else if (stateTime > 10f) { StopEating(); BackToCircling(); }
            return;
        }

        eatClock += dt;
        agent.isStopped = true;

        // absorbing it: the body shrinks and is drawn up into him, shuddering
        float e = Smooth(Mathf.Clamp01(eatClock / Mathf.Max(0.1f, eatTime)));
        float size = Mathf.Lerp(1f, 0.04f, e);
        Vector3 mouth = HeadPos() + transform.forward * 0.25f - Vector3.up * 0.3f;
        Vector3 pivot = Vector3.Lerp(mealPivotStart, mouth, e * e);
        meal.transform.localScale = mealScale * size;
        meal.transform.position = pivot + (mealRootStart - mealPivotStart) * size + Random.insideUnitSphere * 0.03f * (1f - e);
        hips = meal.Body.Hips.position;
        Transform chestT = meal.Body.BodyOf(HumanBodyBones.Chest) ? meal.Body.BodyOf(HumanBodyBones.Chest).transform : meal.Body.Hips;
        Vector3 chest = chestT.position;

        // tentacles tearing at it, digging in and pulling up
        for (int k = 0; k < eaters.Count; k++)
        {
            Reacher r = eaters[k];
            r.weight = Mathf.MoveTowards(r.weight, 1f, dt * 2f);
            Vector3 spot = Vector3.Lerp(hips, chest, (k % 3) / 2f);
            float tear = Mathf.Abs(Mathf.Sin(Time.time * (3f + k) + k * 1.7f)) * (1f - e);
            // wrapped tighter around it as it shrinks
            Vector3 around = Quaternion.AngleAxis(Time.time * 90f + k * 90f, Vector3.up) * Vector3.forward * 0.3f * size;
            r.target = spot + around + Vector3.up * (0.05f + tear * 0.6f) + Random.insideUnitSphere * 0.05f;
            r.bend = Vector3.up * 0.5f;
        }

        // chewing, and the body jerking as it's pulled at
        if (Time.time >= nextChew)
        {
            nextChew = Time.time + Random.Range(0.35f, 0.65f);
            PlayAt(eatSound, "Growth/gib_land_", 6, chest, 0.9f, Random.Range(0.6f, 0.8f));
            Splash(chest + Vector3.up * 0.15f, Vector3.up, 8);
            agitationPulse = Mathf.Max(agitationPulse, 0.5f);
        }

        // shot up too much: drops the meal and comes for the player
        if (eatDamage >= eatInterruptDamage)
        {
            // what's left drops (or is too far gone to be anything but a mess)
            if (size < 0.5f) { Splash(chest, Vector3.up, 40); meal.Consume(); }
            else meal.Body.Unfreeze();
            meal = null;
            StopEating();
            Trigger(RoarId);
            agitationPulse = 1f;
            hungryAt = Time.time + Random.Range(hungerTime.x, hungerTime.y);
            BackToCircling();
            attackTimer = 0.3f;   // straight back on the attack
            return;
        }

        if (eatClock >= eatTime)
        {
            // finished: nothing left but a mess
            Splash(chest, Vector3.up, 60);
            PlayAt(tentacleBeatenSound, "Growth/growth_burst", 0, chest, 0.8f, 0.7f);
            meal.Consume();
            meal = null;
            if (eatHeal > 0f) hp1 = Mathf.Min(phase1Health, hp1 + eatHeal);
            StopEating();
            hungryAt = Time.time + Random.Range(hungerTime.x, hungerTime.y);
            BackToCircling();
        }
    }

    void StopEating()
    {
        foreach (Reacher r in eaters) r.active = false;
        eaters.Clear();
        eating = false;
    }

    // =====================================================================
    // Zombie throw: rips a hanging zombie off its rope and hurls it at the player
    // =====================================================================

    HangingZombie NearestHangingZombie()
    {
        HangingZombie best = null;
        float bestD = zombieGrabRange;
        foreach (HangingZombie hz in HangingZombie.All)
        {
            if (!hz || !hz.Available) continue;
            float d = Vector3.Distance(HeadPos(), hz.GrabPoint);
            if (d < bestD) { bestD = d; best = hz; }
        }
        return best;
    }

    void BeginZombieThrow()
    {
        heldZombie = NearestHangingZombie();
        solo = heldZombie ? Claim() : null;
        if (!heldZombie || solo == null) { heldZombie = null; StartStompApproach(); return; }
        heldZombie.Reserve();
        SetState(State.ZombieThrow);
        nextZombie = Time.time + attackCooldown;
        agent.velocity = Vector3.zero;
        zombieGrabbed = zombieThrown = false;
    }

    void ZombieThrow(float dt)
    {
        Reacher r = solo;
        // lost the zombie before grabbing it (shot down): pull the tentacle back
        if (r == null || (!zombieThrown && (!heldZombie || (!zombieGrabbed && !heldZombie.IsHanging))))
        {
            if (r != null) r.active = false;
            solo = null;
            heldZombie = null;
            BackToCircling();
            return;
        }
        float t = stateTime;
        r.weight = Mathf.MoveTowards(r.weight, 1f, dt * 3f);
        Vector3 fwd = Flat(player.position - transform.position).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
        Vector3 liftPoint = UnderRoof(HeadPos() + Vector3.up * 1.8f - fwd * 0.8f);

        if (t < zombieReachTime)
        {
            // reach out to it on its rope
            r.target = Vector3.Lerp(tentacles.TipPosition(r.i), heldZombie.GrabPoint, Smooth(t / zombieReachTime));
            r.bend = Vector3.up * 0.6f;
            return;
        }
        if (!zombieGrabbed)
        {
            zombieGrabbed = true;
            heldZombie.Grab(GetComponentsInChildren<Collider>());
            PlayAt(grabSound, "Growth/gib_land_", 6, heldZombie.GrabPoint, 1f, 0.9f);
            agitationPulse = 1f;
        }

        float lift = (t - zombieReachTime) / Mathf.Max(0.05f, zombieLiftTime);
        if (lift < 1f)
        {
            // haul it over his head, the body swinging below
            r.target = Vector3.Lerp(r.target, liftPoint, Smooth(lift));
            r.bend = Vector3.up * 0.4f;
            heldZombie.Carry(tentacles.TipPosition(r.i));
            return;
        }

        if (!zombieThrown)
        {
            zombieThrown = true;
            Vector3 vel = cc ? cc.velocity : Vector3.zero;
            vel.y = 0f;
            float T = Mathf.Max(0.3f, zombieFlightTime);
            Vector3 aim = player.position + Vector3.up * 0.8f + vel * T * 0.5f;
            Vector3 from = heldZombie.GrabPoint;
            Vector3 launch = ThrowVelocity(from, aim, ref T, out Vector3 _, 0.6f);
            launch = Vector3.ClampMagnitude(launch, Mathf.Max(3f, zombieThrowSpeedCap));   // hard, but not a cannonball
            heldZombie.Throw(launch, this);
            heldZombie = null;
            PlayAt(throwSound, "Growth/growth_inject", 0, from, 0.6f, 0.7f);
        }

        // follow through, then pull back
        float after = t - zombieReachTime - zombieLiftTime;
        r.target = Vector3.Lerp(liftPoint, HeadPos() + fwd * 2.5f, Smooth(after / 0.2f));
        if (after > 0.25f) r.active = false;
        if (after > 0.8f) { solo = null; BackToCircling(); }
    }

    // =====================================================================
    // Barrel throw: picks up an exploding barrel and hurls it at the player
    // =====================================================================

    ExplodingBarrel NearestBarrel()
    {
        ExplodingBarrel best = null;
        float bestD = barrelGrabRange;
        foreach (ExplodingBarrel b in FindObjectsByType<ExplodingBarrel>(FindObjectsSortMode.None))
        {
            if (!b || !b.Available) continue;
            float dist = Vector3.Distance(HeadPos(), b.CenterPoint);
            if (dist < bestD) { bestD = dist; best = b; }
        }
        return best;
    }

    void BeginBarrelThrow()
    {
        heldBarrel = NearestBarrel();
        solo = heldBarrel ? Claim() : null;
        if (!heldBarrel || solo == null) { heldBarrel = null; StartStompApproach(); return; }
        SetState(State.BarrelThrow);
        nextBarrel = Time.time + attackCooldown;
        agent.velocity = Vector3.zero;
        barrelGrabbed = barrelThrown = false;
    }

    void BarrelThrow(float dt)
    {
        Reacher r = solo;
        // the barrel went off (shot in his grip, or before he got to it): the blast already staggered him if he was close
        if (r == null || !heldBarrel || heldBarrel.Exploded || (!barrelGrabbed && !heldBarrel.Available))
        {
            if (r != null) r.active = false;
            solo = null;
            heldBarrel = null;
            if (state == State.BarrelThrow) BackToCircling();
            return;
        }
        float t = stateTime;
        r.weight = Mathf.MoveTowards(r.weight, 1f, dt * 3f);
        Vector3 fwd = Flat(player.position - transform.position).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
        Vector3 liftPoint = UnderRoof(HeadPos() + Vector3.up * 1.6f - fwd * 0.7f);

        if (t < barrelReachTime)
        {
            r.target = Vector3.Lerp(tentacles.TipPosition(r.i), heldBarrel.CenterPoint, Smooth(t / barrelReachTime));
            r.bend = Vector3.up * 0.6f;
            return;
        }
        if (!barrelGrabbed)
        {
            barrelGrabbed = true;
            heldBarrel.PickUp(GetComponentsInChildren<Collider>());
            PlayAt(grabSound, "Growth/gib_land_", 6, heldBarrel.CenterPoint, 0.7f, 1.1f);
        }

        float lift = (t - barrelReachTime) / Mathf.Max(0.1f, barrelLiftTime);
        if (lift < 1f)
        {
            // raise it high and shake it: the moment to shoot it
            r.target = Vector3.Lerp(r.target, liftPoint, Smooth(Mathf.Min(1f, lift * 1.6f)))
                     + (lift > 0.5f ? Random.insideUnitSphere * 0.05f : Vector3.zero);
            r.bend = Vector3.up * 0.4f;
            heldBarrel.CarryTo(tentacles.TipPosition(r.i));
            return;
        }

        if (!barrelThrown)
        {
            barrelThrown = true;
            Vector3 vel = cc ? cc.velocity : Vector3.zero;
            vel.y = 0f;
            float T = Mathf.Max(0.3f, barrelFlightTime);
            Vector3 aim = player.position + Vector3.up * 0.8f + vel * T * 0.5f;
            Vector3 from = heldBarrel.CenterPoint;
            Vector3 launch = ThrowVelocity(from, aim, ref T, out Vector3 curve);
            heldBarrel.Launch(launch, curve, T);
            heldBarrel = null;
            PlayAt(throwSound, "Growth/growth_inject", 0, from, 0.6f, 0.7f);
        }

        float after = t - barrelReachTime - barrelLiftTime;
        r.target = Vector3.Lerp(liftPoint, HeadPos() + fwd * 2.5f, Smooth(after / 0.2f));
        if (after > 0.25f) r.active = false;
        if (after > 0.8f) { solo = null; BackToCircling(); }
    }

    void DropBarrel()
    {
        if (heldBarrel && barrelGrabbed && !barrelThrown && !heldBarrel.Exploded) heldBarrel.Drop();
        heldBarrel = null;
    }

    // Called by HangingZombie when the thrown body hits the player.
    public void ThrownZombieHit(Vector3 at)
    {
        PlayAt(debrisHitSound, "Enforcer/enforcer_step_", 8, at, 1f, 0.9f);
        HitPlayer(zombieThrowDamage, at, 1.2f);
    }

    // Lets go of a zombie he's holding (interrupted).
    void DropZombie()
    {
        if (heldZombie)
        {
            if (zombieGrabbed && !zombieThrown) heldZombie.Drop(this);
            else if (!zombieGrabbed) heldZombie.Unreserve();   // never got it: it's free again
        }
        heldZombie = null;
    }

    // =====================================================================
    // Too close: a burst of tentacles slams the player away
    // =====================================================================

    int CountActive()
    {
        int n = 0;
        foreach (Reacher r in reachers) if (r.active && r != holding) n++;
        return n;
    }

    void BeginPunish()
    {
        DropBarrel();
        StopEating();
        DropZombie();
        DropHeld();
        DropBarrage();
        tooCloseTime = 0f;
        nextPunish = Time.time + punishCooldown;
        solo = null;
        punishers.Clear();
        // drops whatever he was doing: tentacles already out join in, the rest pull back
        foreach (Reacher r in reachers)
        {
            if (r == holding || !r.active || r.beaten) continue;
            if (punishers.Count < Mathf.Max(1, punishTentacles))
            {
                foreach (GameObject box in r.boxes) if (box) Destroy(box);
                r.boxes.Clear();
                punishers.Add(r);
            }
            else r.active = false;
        }
        for (int k = punishers.Count; k < Mathf.Max(1, punishTentacles); k++)
        {
            Reacher r = Claim();
            if (r == null) break;
            punishers.Add(r);
        }
        if (punishers.Count == 0) return;
        SetState(State.Punish);
        agent.velocity = Vector3.zero;
        attackHit = false;
        agitationPulse = 1f;
        Trigger(RoarId);
        PlayAt(punishSound, "Growth/growth_throb", 0, HeadPos(), 1f, 1.5f);
    }

    void Punish(float dt)
    {
        float t = stateTime;
        Vector3 headPos = HeadPos();
        Vector3 fwd = Flat(player.position - transform.position).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
        Vector3 side = Vector3.Cross(Vector3.up, fwd);
        Vector3 chest = PlayerChest();
        int n = punishers.Count;

        for (int k = 0; k < n; k++)
        {
            Reacher r = punishers[k];
            if (!r.active) continue;
            float across = n > 1 ? Mathf.Lerp(-1f, 1f, k / (float)(n - 1)) : 0f;
            Vector3 spreadOff = side * across * 1.2f + Vector3.up * ((k % 2) * 0.6f - 0.2f);
            r.weight = Mathf.MoveTowards(r.weight, 1f, dt * 6f);
            if (t < punishWindUp)
            {
                // rear back and fan out, shaking
                r.target = headPos + Vector3.up * 1.2f - fwd * 0.8f + spreadOff + Random.insideUnitSphere * 0.1f;
                r.bend = Vector3.up * 0.4f;
            }
            else
            {
                // strike through the player and a bit past
                float e = Mathf.Clamp01((t - punishWindUp) / 0.12f);
                Vector3 strike = chest + fwd * 0.8f + spreadOff * 0.35f;
                Vector3 back = headPos + Vector3.up * 1.2f - fwd * 0.8f + spreadOff;
                r.target = Vector3.Lerp(back, strike, e * e);
                r.bend = spreadOff * (1f - e);
            }
        }

        if (!attackHit && t >= punishWindUp + 0.12f)
        {
            attackHit = true;
            PlayAt(lashHitSound, "Enforcer/enforcer_step_", 8, chest, 1f, 1.2f);
            Splash(chest, -fwd, 12);
            if (FlatDistance() <= punishRange + 1f)
                HitPlayer(punishDamage, transform.position, 1.3f);
        }
        if (t > punishWindUp + 0.45f) foreach (Reacher r in punishers) r.active = false;
        if (t > punishWindUp + 1f)
        {
            punishers.Clear();
            BackToCircling();
        }
    }

    // =====================================================================
    // Sweeping lash: one long tentacle sweeps across at waist height
    // =====================================================================

    void BeginLash()
    {
        solo = Claim();
        if (solo == null) { StartStompApproach(); return; }
        SetState(State.Lash);
        nextLash = Time.time + attackCooldown;
        agent.velocity = Vector3.zero;
        attackForward = Flat(player.position - transform.position).normalized;
        if (attackForward.sqrMagnitude < 0.01f) attackForward = transform.forward;
        attackSide = Random.value < 0.5f ? -1f : 1f;
        attackHit = false;
        floorY = GroundY(transform.position + Vector3.up, transform.position.y);
        prevAngle = attackSide * lashArc;
        lashDucked = false;
    }

    Vector3 LashPoint(float angle, float radius) =>
        Flat(transform.position) + (Quaternion.Euler(0f, angle, 0f) * attackForward) * radius + Vector3.up * (floorY + lashHeight);

    void Lash(float dt)
    {
        Reacher r = solo;
        float t = stateTime;
        float start = attackSide * lashArc, end = -attackSide * lashArc;
        r.weight = Mathf.MoveTowards(r.weight, 1f, dt * 2.5f);

        if (t < lashWindUp)
        {
            // stretch out to one side, trembling just before it swings
            float e = Smooth(t / lashWindUp);
            Vector3 p = LashPoint(start, Mathf.Lerp(1.5f, lashLength, e));
            if (e > 0.6f) p += Random.insideUnitSphere * 0.08f;
            r.target = p;
            r.bend = Vector3.zero;
            prevAngle = start;
        }
        else if (t < lashWindUp + lashSweep)
        {
            float e = (t - lashWindUp) / lashSweep;
            e = e * e * (3f - 2f * e);
            float angle = Mathf.Lerp(start, end, e);
            r.target = LashPoint(angle, lashLength);
            r.bend = (LashPoint(prevAngle, lashLength) - r.target).normalized * 1.5f;   // trails behind the swing

            // did it pass through the player this frame?
            Vector3 to = Flat(player.position - transform.position);
            float pa = Vector3.SignedAngle(attackForward, to, Vector3.up);
            float lo = Mathf.Min(prevAngle, angle), hi = Mathf.Max(prevAngle, angle);
            float headY = (cam ? cam.position.y : player.position.y + 1.6f) - floorY;
            bool passed = pa >= lo && pa <= hi && to.magnitude <= lashLength + 0.4f && to.magnitude > 0.6f;
            if (!attackHit && passed && headY <= lashHeight + 0.25f) lashDucked = true;   // they ducked it
            if (!attackHit && passed && headY > lashHeight + 0.25f)   // crouching ducks under it
            {
                attackHit = true;
                PlayAt(lashHitSound, "Enforcer/enforcer_step_", 8, player.position, 1f, 1.3f);
                HitPlayer(lashDamage, transform.position, 1f);
            }
            prevAngle = angle;
        }
        else
        {
            r.target = LashPoint(end, lashLength * 0.8f);
            if (t > lashWindUp + lashSweep + 0.25f) r.active = false;
            // they ducked it: snap a whip at them while they're still low
            if (lashDucked && lashIntoWhip && t > lashWindUp + lashSweep + 0.2f && FreeCount() > 0 && !(health && health.IsDead))
            {
                r.active = false;   // the lash tentacle pulls back
                solo = null;
                BeginWhip(comboWhipTime);
                return;
            }
            if (t > lashWindUp + lashSweep + 0.8f) { solo = null; BackToCircling(); }
        }
    }

    // =====================================================================
    // Whip snap: draws back, trembles, then snaps out at long range
    // =====================================================================

    void BeginWhip() => BeginWhip(1f);

    void BeginWhip(float timeScale)
    {
        whipScale = timeScale;
        solo = Claim();
        if (solo == null) { StartStompApproach(); return; }
        SetState(State.Whip);
        nextWhip = Time.time + attackCooldown;
        agent.velocity = Vector3.zero;
        attackHit = false;
        aimEnd = PlayerChest();
    }

    void Whip(float dt)
    {
        Reacher r = solo;
        float t = stateTime;
        Vector3 headPos = HeadPos();
        Vector3 fwd = Flat(player.position - transform.position).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
        Vector3 back = headPos + Vector3.up * 1.6f - fwd * 1.8f;
        r.weight = Mathf.MoveTowards(r.weight, 1f, dt * 3f);

        float drawBack = whipDrawBack * whipScale;
        float trembleEnd = drawBack + whipTremble * whipScale;
        if (t < drawBack)
        {
            r.target = Vector3.Lerp(tentacles.TipPosition(r.i), back, Smooth(t / drawBack));
            r.bend = Vector3.up * 0.5f;
        }
        else if (t < trembleEnd)
        {
            if (t - dt < drawBack)
            {
                // aim is locked now: where the player is when it starts trembling
                Vector3 aim = PlayerChest();
                Vector3 dir = aim - headPos;
                float len = Mathf.Min(dir.magnitude + 1f, whipRange);
                aimEnd = headPos + dir.normalized * len;
                PlayAt(whipTrembleSound, "Growth/growth_throb", 0, headPos, 0.7f, 1.4f);
                agitationPulse = 1f;
            }
            r.target = back + Random.insideUnitSphere * 0.15f;
            r.bend = Vector3.up * 0.5f;
        }
        else if (t < trembleEnd + whipSnap)
        {
            float e = (t - trembleEnd) / whipSnap;
            r.target = Vector3.Lerp(back, aimEnd, e * e);
            r.bend = Vector3.up * 0.8f * (1f - e);
        }
        else
        {
            if (!attackHit)
            {
                attackHit = true;
                PlayAt(whipCrackSound, "Enforcer/enforcer_step_", 8, aimEnd, 1f, 1.8f);
                ShakeNear(aimEnd, 6f, 0.4f);
                if (DistanceToSegment(PlayerChest(), headPos, aimEnd) <= whipRadius)
                    HitPlayer(whipDamage, transform.position, 1.2f);
                Splash(aimEnd, -fwd, 10);
            }
            r.target = aimEnd;
            r.bend = Vector3.zero;
            if (t > trembleEnd + whipSnap + 0.25f) r.active = false;
            if (t > trembleEnd + whipSnap + 0.9f) { solo = null; BackToCircling(); }
        }
    }

    static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector3.Distance(p, a + ab * t);
    }

    // =====================================================================
    // Ceiling anchor: grabs the ceiling and hauls himself across the room
    // =====================================================================

    bool BeginAnchor()
    {
        Vector3 to = Flat(player.position - transform.position);
        float d = to.magnitude;
        if (d < 1f) return false;
        Vector3 dir = to / d;
        Vector3 land = player.position - dir * anchorLandShort;
        if (!NavMesh.SamplePosition(land, out NavMeshHit nav, 2f, NavMesh.AllAreas)) return false;
        land = nav.position;

        // nothing in the way at chest height
        Vector3 a = transform.position + Vector3.up * 1.5f, b = land + Vector3.up * 1.5f;
        foreach (RaycastHit h in Physics.RaycastAll(a, (b - a).normalized, Vector3.Distance(a, b), ~0, QueryTriggerInteraction.Ignore))
            if (!Mine(h.collider)) return false;

        // a ceiling to grab, between him and the landing
        Vector3 mid = Vector3.Lerp(transform.position, land, 0.65f);
        float ceil = CeilingAbove(mid);
        if (ceil - transform.position.y > anchorMaxCeiling || ceil - transform.position.y < agent.height + 0.5f) return false;

        anchorPoints.Clear();
        int count = Mathf.Max(2, anchorTentacles);
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        for (int k = 0; k < count; k++)
        {
            Reacher r = Claim();
            if (r == null) break;
            float across = Mathf.Lerp(-1f, 1f, k / (float)(count - 1));
            Vector3 p = mid + side * across * 1.3f + dir * ((k % 2) * 0.8f - 0.4f);
            float y = CeilingAbove(p);
            if (y - transform.position.y > anchorMaxCeiling) y = ceil;
            p.y = y;
            anchorPoints.Add(p);
            r.target = tentacles.TipPosition(r.i);
        }
        if (anchorPoints.Count < 2) { RetractAll(); return false; }

        SetState(State.Anchor);
        nextAnchor = Time.time + attackCooldown;
        agent.velocity = Vector3.zero;
        anchorStart = transform.position;
        anchorLand = land;
        anchorMoving = false;
        Trigger(RoarId);
        return true;
    }

    void Anchor(float dt)
    {
        float t = stateTime;
        int k = 0;
        foreach (Reacher r in reachers)
        {
            if (!r.active || k >= anchorPoints.Count || r == holding) continue;
            r.weight = Mathf.Max(r.weight, Smooth(t / anchorReachTime));
            r.target = anchorPoints[k];
            r.bend = Vector3.up * 0.5f;
            k++;
        }

        if (t < anchorReachTime) return;
        if (!anchorMoving)
        {
            anchorMoving = true;
            agent.updatePosition = false;   // he flies; the agent catches up on landing
            PlayAt(grabSound, "Growth/growth_throb", 0, anchorPoints[0], 0.8f, 0.8f);
        }

        float e = Smooth((t - anchorReachTime) / anchorPullTime);
        float headroom = CeilingAbove(transform.position) - transform.position.y - agent.height - 0.3f;
        float arc = Mathf.Clamp(anchorArc, 0f, Mathf.Max(0f, headroom));
        transform.position = Vector3.Lerp(anchorStart, anchorLand, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * arc;

        if (e >= 1f)
        {
            transform.position = anchorLand;
            agent.Warp(anchorLand);
            agent.updatePosition = true;
            RetractAll();
            PlayAt(anchorLandSound, "Enforcer/enforcer_step_", 8, anchorLand, 1f, 0.6f);
            ShakeNear(anchorLand, 12f, 1f);
            Vector3 off = player.position - anchorLand;
            if (Flat(off).magnitude <= anchorShockRadius && Mathf.Abs(off.y) < 1.5f)
                HitPlayer(anchorDamage, anchorLand, 1f);
            // straight into a fast grab while they're still shaken
            if (anchorIntoGrab && FreeCount() > 0 && !(health && health.IsDead)) BeginGrab(comboGrabSpeed);
            else SetState(State.Recover);
        }
    }

    float CeilingAbove(Vector3 p)
    {
        float best = p.y + 100f;
        foreach (RaycastHit h in Physics.RaycastAll(p + Vector3.up * 1f, Vector3.up, 100f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (Mine(h.collider)) continue;
            if (h.point.y < best) best = h.point.y;
        }
        return best;
    }

    // Tentacles bend around the pillars that are still standing.
    void RefreshPillars()
    {
        if (!tentacles || Time.time < nextPillarRefresh) return;
        RefreshPillarsNow();
    }

    void RefreshPillarsNow()
    {
        if (!tentacles) return;
        nextPillarRefresh = Time.time + 0.5f;
        tentacles.avoid.Clear();
        foreach (BossPillar p in BossPillar.All)
            if (p && !p.IsBroken && p.Col) tentacles.avoid.Add(p.Col);
    }

    // =====================================================================
    // Phase 2: the rolling tentacle ball
    // =====================================================================

    // Starts phase 2 now (called when phase 1 health runs out, or from a puzzle/event).
    public void StartPhase2()
    {
        if (phase != 1) return;
        phase = 2;
        hp2 = phase2Health;

        // drop whatever he was doing
        if (holding != null) ReleasePlayer(true);
        DropHeld();
        DropBarrage();
        DropZombie();
        DropBarrel();
        StopEating();
        foreach (Reacher r in reachers) foreach (GameObject b in r.boxes) if (b) Destroy(b);
        reachers.Clear();
        punishers.Clear();
        throwers.Clear();
        solo = null;

        SetState(State.Recover);
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
        Trigger(RoarId);
        PlayAt(transformSound, "Growth/growth_burst", 0, HeadPos(), 1f, 0.6f);
        ShakeNear(transform.position, 20f, 0.6f);
        agitationPulse = 1f;
        if (phase2Music) CrossfadeTo(phase2Music, 2f);
        onPhase2?.Invoke();
    }

    // Body goes limp and the tentacles grow into a ball around his head.
    void BeginBall()
    {
        model = animator ? animator.transform : transform;
        if (animator)
        {
            Transform hips = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (hips && head) headUpLocal = model.InverseTransformDirection(head.position - hips.position);
            Transform lf = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            if (lf && head) bodyLength = Mathf.Max(0.5f, head.position.y - lf.position.y);
            if (animator.isHuman)
            {
                AddLimb(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
                AddLimb(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
                AddLimb(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
                AddLimb(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            }
            animator.enabled = false;   // limp from here on: the script moves the bones
        }
        if (headUpLocal.sqrMagnitude < 0.0001f) headUpLocal = Vector3.up;
        limp = true;

        // the AI keeps steering on the NavMesh; the body is moved by hand
        agent.updatePosition = false;
        agent.radius = ballRadius * 0.6f;   // smaller, so zombies don't swerve out of the way before he reaches them
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        agent.avoidancePriority = 0;
        agent.height = ballRadius * 2f;
        agent.autoBraking = false;
        agent.stoppingDistance = 0f;
        groundPos = lastGround = agent.nextPosition;
        headStart = HeadPos();
        ballCenter = headStart;

        if (bodyCapsule) bodyCapsule.enabled = false;
        if (kneel) { kneel.amount = 0f; kneel.enabled = false; }
        // the ball plows through pillars instead of going around them
        if (tentacles) tentacles.avoid.Clear();
        foreach (BossPillar p in BossPillar.All) if (p) p.SetBlocksPath(false);
        EnforcerFootsteps steps = GetComponent<EnforcerFootsteps>();
        if (steps) steps.enabled = false;

        // one big shootable sphere for the ball
        var go = new GameObject("Tentacle Ball Hitbox");
        go.transform.SetParent(transform, false);
        go.layer = 0;
        ballCollider = go.AddComponent<SphereCollider>();
        ballCollider.radius = 0.5f;
        BossTentacleHitbox hb = go.AddComponent<BossTentacleHitbox>();
        hb.boss = this;
        hb.tentacle = -1;

        // more tentacles for a dense ball, then spread them evenly over it
        if (tentacles && ballCopies > 0) tentacles.AddClones(ballCopies);
        int n = tentacles ? tentacles.Count : 0;
        ballDirs = new Vector3[n];
        float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
        for (int k = 0; k < n; k++)
        {
            float y = 1f - 2f * (k + 0.5f) / n;
            float rr = Mathf.Sqrt(1f - y * y);
            float th = golden * k;
            ballDirs[k] = new Vector3(Mathf.Cos(th) * rr, y, Mathf.Sin(th) * rr);
        }
        if (tentacles && tentacles.Hub) hubRestScale = tentacles.Hub.localScale;
        stateTime = 0f;
    }

    void AddLimb(HumanBodyBones a, HumanBodyBones b, HumanBodyBones c)
    {
        Transform ta = animator.GetBoneTransform(a), tb = animator.GetBoneTransform(b), tc = animator.GetBoneTransform(c);
        if (ta && tb) limbs.Add(new[] { ta, tb });
        if (tb && tc) limbs.Add(new[] { tb, tc });
    }

    void Phase2(float dt)
    {
        if (phase == 3) { Beaten(dt); return; }
        if (phase >= 4) return;

        // screaming before it turns
        if (!limp)
        {
            if (tentacles) tentacles.agitation = 1f;
            if (stateTime >= 1f) BeginBall();
            return;
        }

        float grow = Smooth(stateTime / Mathf.Max(0.1f, transformTime - 1f));
        radiusNow = Mathf.Lerp(0.6f, ballRadius, grow);
        if (tentacles && tentacles.Hub) tentacles.Hub.localScale = hubRestScale * Mathf.Lerp(1f, ballGrowth, grow);
        if (tentacles) tentacles.agitation = Mathf.MoveTowards(tentacles.agitation, 0.6f, dt);

        if (grow < 1f)
        {
            // rising into a ball where he stands
            groundPos = lastGround = agent.nextPosition;
            ballCenter = Vector3.Lerp(headStart, groundPos + Vector3.up * radiusNow, grow);
            churn += churnSpeed * dt;
            ShapeBall(grow);
            return;
        }

        Roll(dt);
        ShapeBall(1f);
    }

    void Roll(float dt)
    {
        // just smashed a pillar: slowed for a moment, building back up
        float slow = 1f;
        if (Time.time < slowUntil) slow = Mathf.Lerp(1f, slowTo, (slowUntil - Time.time) / slowLength);
        agent.speed = rollSpeed * pace * slow;
        agent.acceleration = rollAcceleration * pace;
        chargeTime += dt;

        // player knocked down: break off and give them room to get up
        bool playerDown = (knockdown && knockdown.IsKnockedDown) || (health && health.IsDead);
        if (playerDown)
        {
            if (!playerWasDown)
            {
                // just knocked them over: roll off somewhere else to come again from
                playerWasDown = true;
                if (ballMove != BallMove.Windup) StartWindup();
                Vector3 away = Flat(groundPos - player.position);
                Vector3 dir = away.sqrMagnitude > 0.01f ? away.normalized : -transform.forward;
                dir = Quaternion.Euler(0f, Random.Range(-50f, 50f), 0f) * dir;
                Vector3 spot = player.position + dir * retreatDistance;
                if (NavMesh.SamplePosition(spot, out NavMeshHit back, 4f, NavMesh.AllAreas)) retreatPoint = back.position;
                else retreatPoint = groundPos;
                agent.isStopped = false;
                agent.SetDestination(retreatPoint);
            }
            churn += churnSpeed * dt;
            agent.speed = rollSpeed * pace * 0.7f;
            agent.isStopped = Flat(retreatPoint - groundPos).magnitude < 1f;   // there: wait, spinning
            chargeTime = 0f;   // no revving toward them while they're down
        }
        else if (playerWasDown)
        {
            playerWasDown = false;
            StartWindup();   // they're up: a full rev-up before the next move, as a warning
        }

        switch (playerDown ? BallMove.Windup : ballMove)
        {
            case BallMove.Windup:
                if (playerDown) break;   // handled above
                // spin in place, revving up
                agent.isStopped = true;
                churn += churnSpeed * 4f * dt;
                if (chargeTime >= chargeWindUp / pace) PickBallMove();
                break;

            case BallMove.Charge:
                churn += churnSpeed * dt;
                // keeps steering at the player until he's close, then commits
                if (chargeTime < 2f && Flat(player.position - groundPos).magnitude > radiusNow + 4f)
                {
                    repathTimer -= dt;
                    if (repathTimer <= 0f)
                    {
                        repathTimer = 0.25f;
                        Vector3 dirC = Flat(player.position - groundPos).normalized;
                        Vector3 tgt = player.position + dirC * chargeOvershoot;
                        if (NavMesh.SamplePosition(tgt, out NavMeshHit th, 4f, NavMesh.AllAreas)) agent.SetDestination(th.position);
                    }
                }
                if ((!agent.pathPending && agent.remainingDistance < 1f) || chargeTime > chargeMaxTime)
                {
                    StartWindup();
                    // sometimes he barely stops before coming again
                    if (Random.value < chainChance) chargeTime = chargeWindUp / pace * 0.6f;
                }
                break;

            case BallMove.Spiral:
                Spiral(dt);
                break;

            case BallMove.Spike:
                Spike(dt);
                break;

            case BallMove.BackOff:
                churn += churnSpeed * dt;
                agent.speed = rollSpeed * pace * 0.8f * slow;
                if ((!agent.pathPending && agent.remainingDistance < 1.5f) || chargeTime > runUpBackOffTime) StartRev();
                break;

            case BallMove.RunUp:
                RunUp(dt, slow);
                break;

            case BallMove.Barrage:
                agent.isStopped = true;
                churn += churnSpeed * 0.5f * dt;
                BallBarrage(dt);
                break;



        }

        if (ballMove != BallMove.Barrage) EaseArmsBack(dt);

        // spikes and swelling ease away when he's doing something else
        if (ballMove != BallMove.Spike)
        {
            spikeAmount = Mathf.MoveTowards(spikeAmount, 0f, dt * 2.5f);
            swell = Mathf.MoveTowards(swell, 0f, dt);
            if (ballMove != BallMove.RunUp) shiverAmt = 0f;
        }

        // follow the agent and roll with the ground covered
        groundPos = agent.nextPosition;
        Vector3 moved = groundPos - lastGround;
        moved.y = 0f;
        lastGround = groundPos;
        ballVel = dt > 0f ? moved / dt : Vector3.zero;
        ballCenter = groundPos + Vector3.up * radiusNow + Random.insideUnitSphere * shiverAmt;
        float dist = moved.magnitude;
        if (dist > 0.0001f)
        {
            Vector3 axis = Vector3.Cross(Vector3.up, moved / dist);
            roll = Quaternion.AngleAxis(dist / Mathf.Max(0.1f, radiusNow) * Mathf.Rad2Deg, axis) * roll;
            rollTravel += dist;
            if (rollTravel > radiusNow * Mathf.PI)   // a thud every half turn
            {
                rollTravel = 0f;
                PlayAt(stompSound, "Enforcer/enforcer_step_", 8, groundPos, 0.7f, 0.6f);
                ShakeNear(groundPos, 10f, 0.25f);
            }
        }

        // smash through any pillar it rolls into, and get stunned
        if (ballMove == BallMove.Charge || ballMove == BallMove.Spiral || ballMove == BallMove.BackOff || (ballMove == BallMove.RunUp && runUpGoing))
        {
            foreach (BossPillar p in BossPillar.All)
            {
                if (!p || p.IsBroken || !p.Col) continue;
                Vector3 cp = p.ClosestPoint(ballCenter);
                if (Flat(cp - ballCenter).magnitude > radiusNow * 0.95f || cp.y > ballCenter.y + radiusNow) continue;
                SmashPillar(p);
                break;
            }
        }

        BowlZombies();

        // run over the player
        Vector3 off = player.position - (ballCenter - Vector3.up * radiusNow);
        if (!playerDown && Time.time >= nextRollHit && Flat(off).magnitude < radiusNow + 0.5f && off.y < radiusNow * 2f && off.y > -1f)
        {
            nextRollHit = Time.time + 1f;
            bool fast = ballMove == BallMove.RunUp && runUpGoing;
            HitPlayer(fast ? runUpDamage : rollDamage, ballCenter, fast ? 1.5f : 1.4f);
            agitationPulse = 1f;
        }
    }

    // Zombies in the way are sent flying, and hanging ones are knocked off their ropes.
    // Touching the ball or any of its tentacles counts.
    void BowlZombies()
    {
        segStarts.Clear();
        segEnds.Clear();
        bool gathered = false;
        float touch = tentacleTouchRadius * Mathf.Max(1f, ballGrowth * 0.5f);
        float reach = radiusNow + zombieHitPadding + touch;   // generous: the tentacles writhe out past the ball's edge
        Vector3 push = Flat(ballVel);
        float speed = push.magnitude;

        // anything with a collider overlapping the ball counts too (whatever its feet and hips are doing)
        overlapHits.Clear();
        foreach (Collider c in Physics.OverlapSphere(ballCenter, radiusNow + zombieHitPadding, ~0, QueryTriggerInteraction.Collide))
        {
            ZombieAI oz = c.GetComponentInParent<ZombieAI>();
            if (oz) overlapHits.Add(oz);
        }
        for (int i = ZombieAI.All.Count - 1; i >= 0; i--)
        {
            ZombieAI z = ZombieAI.All[i];
            if (!z || !z.Body) continue;
            // closest of its feet and its hips (they can be apart, e.g. mid-stride or lying down)
            Transform zh = z.Body.Hips;
            Vector3 feet = z.transform.position;
            Vector3 zp = zh ? zh.position : feet;
            float flat = Mathf.Min(Flat(feet - groundPos).magnitude, Flat(zp - groundPos).magnitude);
            if (flat > radiusNow * 2.5f + 3f) continue;   // nowhere near
            bool hit = overlapHits.Contains(z)
                    || (flat <= reach && zp.y <= ballCenter.y + radiusNow + zombieHitPadding && zp.y >= groundPos.y - 1.5f);
            if (!hit && tentacles)
            {
                if (!gathered) { tentacles.GatherSegments(segStarts, segEnds); gathered = true; }
                Vector3 top = z.Body.Head ? z.Body.Head.position : feet + Vector3.up * 1.7f;
                hit = TouchesAny(feet + Vector3.up * 0.2f, top, touch);
            }
            if (!hit) continue;
            Vector3 off = zp - ballCenter;
            if (bowled.TryGetValue(z, out float last) && Time.time - last < 0.6f) continue;
            bowled[z] = Time.time;
            Vector3 away = Flat(off).sqrMagnitude > 0.01f ? Flat(off).normalized : (speed > 0.1f ? push / speed : transform.forward);
            Vector3 v = away * (3f + speed * 0.6f) + push * 0.5f + Vector3.up * (2.5f + speed * 0.2f);
            if (!ghosted.Contains(z) && ballCollider)
            {
                ghosted.Add(z);
                foreach (Collider zc in z.Body.AllColliders())
                    foreach (Collider mine in GetComponentsInChildren<Collider>()) if (mine && zc) Physics.IgnoreCollision(zc, mine);
            }
            z.KnockFlying(v);
            if (!loggedBowl) { loggedBowl = true; Debug.Log($"BossAI: rolled into zombie '{z.name}' and sent it flying.", z); }
            PlayAt(debrisHitSound, "Enforcer/enforcer_step_", 8, zp, 0.8f, 1f);
        }
        foreach (HangingZombie hz in HangingZombie.All)
        {
            if (!hz || !hz.IsHanging) continue;
            Vector3 off = hz.GrabPoint - ballCenter;
            if (Flat(off).magnitude > radiusNow * 2.5f + 3f) continue;
            // anything hanging low enough to be in the ball's way, or brushed by a tentacle
            bool hit = Flat(off).magnitude <= reach + 0.3f && off.y <= radiusNow + 1.6f;
            if (!hit && tentacles)
            {
                if (!gathered) { tentacles.GatherSegments(segStarts, segEnds); gathered = true; }
                hit = TouchesAny(hz.GrabPoint, hz.FeetPoint, touch);
            }
            if (!hit) continue;
            Vector3 away = Flat(off).sqrMagnitude > 0.01f ? Flat(off).normalized : transform.forward;
            hz.KnockOff(away * (3f + speed * 0.5f) + Flat(ballVel) * 0.5f + Vector3.up * 2f);
        }
    }

    // Does the body (a line from a to b) come within 'radius' of any tentacle segment?
    bool TouchesAny(Vector3 a, Vector3 b, float radius)
    {
        float r2 = radius * radius;
        for (int k = 0; k < segStarts.Count; k++)
            if (SegmentGap2(a, b, segStarts[k], segEnds[k]) < r2) return true;
        return false;
    }

    // Squared closest distance between two line segments.
    static float SegmentGap2(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float s, t;
        if (a <= 1e-6f && e <= 1e-6f) return r.sqrMagnitude;
        if (a <= 1e-6f) { s = 0f; t = Mathf.Clamp01(f / e); }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-6f) { t = 0f; s = Mathf.Clamp01(-c / a); }
            else
            {
                float b = Vector3.Dot(d1, d2), denom = a * e - b * b;
                s = denom != 0f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                t = (b * s + f) / e;
                if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
            }
        }
        return ((p1 + d1 * s) - (p2 + d2 * t)).sqrMagnitude;
    }

    void StartWindup()
    {
        ballMove = BallMove.Windup;
        chargeTime = 0f;
        charging = false;
    }

    void PickBallMove()
    {
        float edge = Flat(player.position - groundPos).magnitude - radiusNow;
        float wc = chargeWeight, ws = spiralWeight, wk = edge <= spikeUseRange ? spikeWeight * 2f : 0f;   // close: spikes are likely
        float wr = runUpWeight;
        // he'd rather run into the player than anything else
        wc *= 2f;
        wr *= 1.3f;
        ws *= 0.7f;
        float wb = edge >= ballBarrageMinRange ? ballBarrageWeight : 0f;
        float roll2 = Random.value * Mathf.Max(0.0001f, wc + ws + wk + wr + wb);
        chargeTime = 0f;
        if (roll2 < wb) { BeginBallBarrage(); return; }
        roll2 -= wb;
        if (roll2 < wk) BeginSpike();
        else if (roll2 < wk + ws) BeginSpiral();
        else if (roll2 < wk + ws + wr) BeginRunUp();
        else BeginCharge();
    }

    void BeginCharge()
    {
        Vector3 vel = cc ? cc.velocity : Vector3.zero;
        vel.y = 0f;
        Vector3 aim = player.position + vel * Mathf.Min(1f, chargeLead * pace);
        Vector3 dir = Flat(aim - groundPos);
        if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
        chargeTarget = aim + dir.normalized * chargeOvershoot;
        if (NavMesh.SamplePosition(chargeTarget, out NavMeshHit hit, 4f, NavMesh.AllAreas)) chargeTarget = hit.position;
        agent.isStopped = false;
        agent.SetDestination(chargeTarget);
        ballMove = BallMove.Charge;
        charging = true;
        PlayAt(rollSound, "Growth/growth_throb", 0, ballCenter, 1f, 0.6f);
    }

    void SmashPillar(BossPillar p)
    {
        p.Smash(ballCenter);
        PlayAt(stompSound, "Enforcer/enforcer_step_", 8, p.transform.position, 1f, 0.5f);
        Splash(ballCenter, -ballVel.normalized + Vector3.up, 30);
        ShakeNear(ballCenter, 14f, 0.9f);
        agitationPulse = 1f;
        // slams straight through, losing some speed for a moment
        slowTo = p.slowTo;
        slowLength = Mathf.Max(0.1f, p.slowTime);
        slowUntil = Time.time + slowLength;
        agent.velocity *= p.slowTo;
    }

    // ---- run-up charge: backs off far away, revs up, then builds up huge speed into the player ----

    void BeginRunUp()
    {
        // the furthest open spot from the player, on his side of them (so he doesn't roll through them backing off)
        Vector3 fromPlayer = Flat(groundPos - player.position);
        Vector3 mySide = fromPlayer.sqrMagnitude > 0.01f ? fromPlayer.normalized : -player.forward;
        Vector3 best = groundPos;
        float bestScore = float.MinValue;
        for (int k = 0; k < 12; k++)
        {
            Vector3 dir = Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward;
            if (Vector3.Dot(dir, mySide) < -0.2f) continue;
            if (!NavMesh.SamplePosition(player.position + dir * runUpDistance, out NavMeshHit hit, 4f, NavMesh.AllAreas)) continue;
            float score = Flat(hit.position - player.position).magnitude + Vector3.Dot(dir, mySide) * 2f;
            if (score > bestScore) { bestScore = score; best = hit.position; }
        }
        if (Flat(best - player.position).magnitude < 7f) { BeginCharge(); return; }   // no room for a run-up

        ballMove = BallMove.BackOff;
        agent.isStopped = false;
        agent.SetDestination(best);
        runUpGoing = false;
    }

    void StartRev()
    {
        ballMove = BallMove.RunUp;
        chargeTime = 0f;
        runUpGoing = false;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
        PlayAt(rollSound, "Growth/growth_throb", 0, ballCenter, 1f, 0.5f);
        agitationPulse = 1f;
    }

    void RunUp(float dt, float slow)
    {
        if (!runUpGoing)
        {
            // spinning furiously in place, shivering with it
            agent.isStopped = true;
            churn += churnSpeed * 7f * dt;
            float rev = runUpRev / pace;
            shiverAmt = 0.03f * radiusNow * Mathf.Clamp01(chargeTime / rev);
            agitationPulse = 1f;
            if (chargeTime >= rev)
            {
                shiverAmt = 0f;
                Vector3 dir = Flat(player.position - groundPos);
                if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
                chargeTarget = player.position + dir.normalized * (chargeOvershoot + 3f);
                if (NavMesh.SamplePosition(chargeTarget, out NavMeshHit hit, 4f, NavMesh.AllAreas)) chargeTarget = hit.position;
                agent.isStopped = false;
                agent.SetDestination(chargeTarget);
                runUpGoing = true;
                chargeTime = 0f;
                PlayAt(transformSound, "Growth/growth_burst", 0, ballCenter, 0.8f, 0.7f);
            }
            return;
        }

        // away he goes, faster and faster
        churn += churnSpeed * 2f * dt;
        agent.speed = runUpSpeed * pace * slow;
        agent.acceleration = runUpAcceleration * pace;
        if ((!agent.pathPending && agent.remainingDistance < 1f) || chargeTime > 4f) StartWindup();
    }

    // ---- chunk barrage: a few tentacles rip up the floor around the ball and hurl it ----

    void BeginBallBarrage()
    {
        DropBallArms();
        ballArms.Clear();
        ballMove = BallMove.Barrage;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
        barrageFired = 0;
        int n = tentacles ? tentacles.Count : 0;
        int count = Mathf.Min(Mathf.Max(1, barrageTentacles), n);
        if (count == 0) { StartWindup(); return; }
        // the tentacles nearest the player's side
        Vector3 toP = Flat(player.position - groundPos).normalized;
        var order = new List<int>();
        for (int k = 0; k < n; k++) order.Add(k);
        order.Sort((x, y) => Vector3.Dot(tentacles.TipPosition(y) - ballCenter, toP).CompareTo(Vector3.Dot(tentacles.TipPosition(x) - ballCenter, toP)));
        float cycle = Mathf.Max(0.3f, barrageCycle / pace);
        for (int c = 0; c < count; c++)
            ballArms.Add(new BallArm { k = order[c], slot = c, clock = -0.4f - c * cycle / count, target = tentacles.TipPosition(order[c]) });
        PlayAt(grabSound, "Growth/growth_throb", 0, ballCenter, 1f, 0.8f);
    }

    void BallBarrage(float dt)
    {
        Vector3 fwd = Flat(player.position - groundPos);
        fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : transform.forward;
        Vector3 side = Vector3.Cross(Vector3.up, fwd);
        float cycle = Mathf.Max(0.3f, barrageCycle / pace);
        float digT = cycle * 0.4f, liftT = cycle * 0.35f;
        int n = ballArms.Count;
        bool allDone = true;

        foreach (BallArm arm in ballArms)
        {
            if (arm.done) { arm.blend = Mathf.MoveTowards(arm.blend, 0f, dt * 2f); continue; }
            allDone = false;
            arm.clock += dt;
            arm.blend = Mathf.MoveTowards(arm.blend, 1f, dt * 4f);
            float across = n > 1 ? Mathf.Lerp(-1f, 1f, arm.slot / (float)(n - 1)) : 0f;
            Vector3 liftPoint = UnderRoof(ballCenter + Vector3.up * (radiusNow + 1.3f) + side * across * radiusNow * 0.8f - fwd * 0.3f);
            arm.bend = Vector3.up * radiusNow * 0.4f + side * across * radiusNow * 0.5f;
            if (arm.clock < 0f) { arm.target = liftPoint; continue; }

            int c = Mathf.FloorToInt(arm.clock / cycle);
            float local = arm.clock - c * cycle;
            if (c != arm.cycle)
            {
                if (barrageFired >= ballBarrageShots) { arm.done = true; continue; }
                arm.cycle = c;
                arm.thrown = false;
                arm.chunk = null;
                // a spot on the floor just outside the ball, on the player's side
                Vector3 p = groundPos + Quaternion.Euler(0f, Random.Range(-70f, 70f) + across * 20f, 0f) * fwd * (radiusNow + Random.Range(0.6f, 1.4f));
                p.y = GroundY(p + Vector3.up * 1.5f, groundPos.y);
                arm.dig = p;
            }

            if (local < digT)
            {
                arm.target = Vector3.Lerp(liftPoint, arm.dig + Vector3.down * 0.1f, Smooth(local / digT));
            }
            else if (local < digT + liftT)
            {
                if (!arm.chunk && !arm.thrown)
                {
                    arm.chunk = MakeChunk(arm.dig, barrageChunkSize * Random.Range(0.9f, 1.4f));
                    foreach (Collider mine in GetComponentsInChildren<Collider>())
                        foreach (Collider col in arm.chunk.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(mine, col);
                    Splash(arm.dig + Vector3.up * 0.1f, Vector3.up, 10);
                    PlayAt(ripSound, "Enforcer/enforcer_step_", 8, arm.dig, 0.7f, 0.9f);
                }
                arm.target = Vector3.Lerp(arm.dig, liftPoint, Smooth((local - digT) / liftT));
                if (arm.chunk) arm.chunk.position = tentacles.TipPosition(arm.k);
            }
            else
            {
                if (!arm.thrown)
                {
                    arm.thrown = true;
                    if (arm.chunk) Fling(arm.chunk);
                    arm.chunk = null;
                    barrageFired++;
                }
                float e = (local - digT - liftT) / Mathf.Max(0.01f, cycle - digT - liftT);
                arm.target = Vector3.Lerp(ballCenter + fwd * (radiusNow + 2f) + Vector3.up * radiusNow, liftPoint, Smooth(e));
            }
        }
        if (allDone) StartWindup();
    }

    // Arms slide back into the ball once the barrage is over.
    void EaseArmsBack(float dt)
    {
        if (ballArms.Count == 0) return;
        DropBallArms();
        for (int i = ballArms.Count - 1; i >= 0; i--)
        {
            ballArms[i].done = true;
            ballArms[i].blend = Mathf.MoveTowards(ballArms[i].blend, 0f, dt * 2f);
            if (ballArms[i].blend <= 0f) ballArms.RemoveAt(i);
        }
    }

    // Lets go of any chunk a ball tentacle is still holding.
    void DropBallArms()
    {
        foreach (BallArm arm in ballArms)
        {
            if (!arm.chunk) continue;
            Rigidbody rb = arm.chunk.GetComponent<Rigidbody>();
            if (rb) rb.isKinematic = false;
            arm.chunk = null;
        }
    }

    // ---- spike burst ----

    void BeginSpike()
    {
        ballMove = BallMove.Spike;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
        spikeHit = false;
        PlayAt(whipTrembleSound, "Growth/growth_throb", 0, ballCenter, 1f, 1.1f);
    }

    void Spike(float dt)
    {
        float t = chargeTime;
        agent.isStopped = true;
        float windUp = spikeWindUp / pace;
        if (t < windUp)
        {
            // shiver and swell: the warning
            float e = t / windUp;
            swell = 0.12f * Smooth(e);
            spikeAmount = 0f;
            churn += churnSpeed * 0.2f * dt;
            agitationPulse = 1f;
            shiverAmt = 0.04f * radiusNow * e;
            return;
        }
        shiverAmt = 0f;
        float out1 = t - windUp;
        if (out1 < 0.08f) spikeAmount = Smooth(out1 / 0.08f);
        else if (out1 < 0.08f + spikeHold) spikeAmount = 1f;
        else spikeAmount = 1f - Smooth((out1 - 0.08f - spikeHold) / 0.4f);
        swell = Mathf.MoveTowards(swell, 0f, dt);

        if (!spikeHit && out1 >= 0.06f)
        {
            spikeHit = true;
            PlayAt(transformSound, "Growth/growth_burst", 0, ballCenter, 1f, 1.3f);
            ShakeNear(ballCenter, 10f, 0.6f);
            Vector3 off = player.position - groundPos;
            if (Flat(off).magnitude <= radiusNow * spikeLength + 0.2f && off.y < radiusNow * (spikeLength + 1f) && off.y > -1f)
                HitPlayer(spikeDamage, ballCenter, 1.3f);
        }
        if (out1 >= 0.08f + spikeHold + 0.4f) { spikeAmount = 0f; StartWindup(); }
    }

    // ---- spiral in ----

    void BeginSpiral()
    {
        ballMove = BallMove.Spiral;
        Vector3 from = Flat(groundPos - player.position);
        spiralRadius = Mathf.Clamp(from.magnitude, radiusNow + 2f, Mathf.Max(radiusNow + 2.5f, spiralStartDistance));
        spiralAngle = Mathf.Atan2(from.z, from.x);
        spiralDir = Random.value < 0.5f ? -1f : 1f;
        agent.isStopped = false;
        PlayAt(rollSound, "Growth/growth_throb", 0, ballCenter, 1f, 0.7f);
    }

    void Spiral(float dt)
    {
        churn += churnSpeed * dt;
        float slow = Time.time < slowUntil ? slowTo : 1f;
        agent.speed = spiralSpeed * pace * slow;
        agent.acceleration = rollAcceleration * 2f * pace;
        // orbit the player, closing the circle
        spiralRadius = Mathf.Max(0f, spiralRadius - spiralTighten * pace * dt);
        spiralAngle += spiralDir * spiralSpeed * pace / Mathf.Max(1f, spiralRadius) * dt;
        Vector3 ahead = player.position + new Vector3(Mathf.Cos(spiralAngle + spiralDir * 0.5f), 0f, Mathf.Sin(spiralAngle + spiralDir * 0.5f)) * spiralRadius;
        if (NavMesh.SamplePosition(ahead, out NavMeshHit hit, 2f, NavMesh.AllAreas)) agent.SetDestination(hit.position);
        else spiralDir = -spiralDir;   // wall: go round the other way
        if (spiralRadius <= radiusNow * 0.6f || chargeTime > spiralMaxTime / pace) StartWindup();
    }

    // ---- shed tentacles ----

    void SpawnShed(Vector3 at)
    {
        sheds.RemoveAll(x => !x);
        if (sheds.Count >= shedMax || !tentacles) return;
        GameObject piece = tentacles.Detach(Random.Range(0, tentacles.OriginalCount), at);
        if (!piece) return;
        ShedTentacle st = piece.AddComponent<ShedTentacle>();
        st.boss = this;
        st.player = player;
        st.hp = shedHealth;
        st.reach = shedReach;
        st.lifetime = shedLifetime;
        st.Setup(GroundY(at + Vector3.up * 0.5f, groundPos.y));
        sheds.Add(st);
        Splash(at, (at - ballCenter).normalized, 25);
        PlayAt(tentacleBeatenSound, "Growth/growth_burst", 0, at, 0.7f, 1.3f);
    }

    // Called by ShedTentacle.
    public void ShedEffect(Vector3 at, int amount, bool sound)
    {
        Splash(at, Vector3.up, amount);
        if (sound) PlayAt(tentacleHitSound, "Growth/gib_land_", 6, at, 0.7f, 1.2f);
    }

    public void ShedLash(Vector3 from)
    {
        if (!player || (health && health.IsDead)) return;
        if (health) health.TakeDamage(shedDamage);
        if (look) look.AddShake(0.5f, Flat(player.position - from), true);
        if (rumble) rumble.Shake(0.4f, 0.6f, 0.2f);
        PlayAt(lashHitSound, "Enforcer/enforcer_step_", 8, player.position, 0.7f, 1.6f);
    }

    // Every tentacle reaches out to its own spot on the ball, curling along the surface.
    void ShapeBall(float weight)
    {
        if (ballCollider)
        {
            ballCollider.transform.position = ballCenter;
            ballCollider.transform.rotation = Quaternion.identity;
            float s = Mathf.Max(0.0001f, ballCollider.transform.lossyScale.x);
            ballCollider.radius = radiusNow / s;
        }
        if (!tentacles || ballDirs == null) return;
        Quaternion spin = roll * Quaternion.AngleAxis(churn, new Vector3(0.3f, 1f, 0.2f).normalized);
        float time = Time.time;
        float sizeScale = radiusNow / Mathf.Max(0.1f, ballRadius);
        float wiggleMul = tentacles.reachWiggle > 0.0001f ? ballWiggle * sizeScale / tentacles.reachWiggle : 0f;
        float ws = ballWiggleSpeed * (0.6f + tentacles.agitation);   // faster when he's worked up
        for (int k = 0; k < ballDirs.Length && k < tentacles.Count; k++)
        {
            Vector3 dir = spin * ballDirs[k];
            Vector3 swirl = Vector3.Cross(dir, spin * Vector3.up);
            if (swirl.sqrMagnitude < 0.01f) swirl = Vector3.Cross(dir, Vector3.right);
            swirl.Normalize();
            Vector3 swirl2 = Vector3.Cross(dir, swirl);

            // each tip writhes in its own little loop on the surface, and bobs in and out
            float a = time * ws + k * 2.39f;
            Vector3 writhe = (swirl * Mathf.Sin(a) + swirl2 * Mathf.Sin(a * 1.37f + 1.1f)) * ballWrithe * sizeScale;
            float bob = 1f + Mathf.Sin(a * 0.8f + k) * 0.12f;
            Vector3 target = ballCenter + dir * radiusNow * (bob + swell) + writhe;
            if (spikeAmount > 0f) target = Vector3.Lerp(target, ballCenter + dir * radiusNow * spikeLength, spikeAmount);   // shoot straight out

            // wriggle along the length, and the bow of each one sways too (spikes go rigid)
            tentacles.Get(k).wiggle = wiggleMul * (1f - spikeAmount);
            Vector3 bend = (swirl * (0.8f + Mathf.Sin(a * 0.6f) * 0.3f) + swirl2 * Mathf.Cos(a * 0.7f) * 0.3f) * radiusNow * (1f - spikeAmount);
            foreach (BallArm arm in ballArms)
            {
                if (arm.k != k) continue;
                target = Vector3.Lerp(target, arm.target, arm.blend);
                bend = Vector3.Lerp(bend, arm.bend, arm.blend);
                tentacles.Get(k).wiggle = Mathf.Lerp(tentacles.Get(k).wiggle, 1f, arm.blend);
                break;
            }
            tentacles.SetReach(k, weight, target, bend);
        }
    }

    // After everything moves: hang the limp body off the ball, arms and legs dangling.
    void PoseBody(float dt)
    {
        if (!limp || !model || !head) return;

        // hangs off the trailing side, dragging along the floor
        Vector3 trailing = ballVel.sqrMagnitude > 0.05f ? -ballVel.normalized : Flat(hangDir).normalized;
        if (trailing.sqrMagnitude < 0.01f) trailing = -transform.forward;
        float down = Mathf.Clamp01(radiusNow * 0.95f / bodyLength);
        Vector3 want = (Vector3.down * down + trailing * Mathf.Sqrt(1f - down * down)).normalized;
        hangDir = Vector3.Slerp(hangDir, want, 1f - Mathf.Exp(-3f * dt));

        // point the body along the hang, then put the head in the ball
        Vector3 upNow = model.rotation * headUpLocal;
        Quaternion target = Quaternion.FromToRotation(upNow, -hangDir) * model.rotation;
        model.rotation = Quaternion.Slerp(model.rotation, target, 1f - Mathf.Exp(-8f * dt));
        Vector3 anchor = ballCenter + hangDir * radiusNow * 0.35f;
        model.position += anchor - head.position;

        // arms and legs swing toward the floor
        float k = 1f - Mathf.Exp(-6f * dt);
        foreach (Transform[] seg in limbs)
        {
            Vector3 cur = seg[1].position - seg[0].position;
            if (cur.sqrMagnitude < 0.000001f) continue;
            Vector3 g = (Vector3.down - ballVel * 0.08f).normalized;
            Vector3 next = Vector3.Slerp(cur.normalized, g, k);
            seg[0].rotation = Quaternion.FromToRotation(cur, next) * seg[0].rotation;
        }
    }

    void BallShot(float damage, Vector3 point)
    {
        if (phase != 2 || !limp) return;
        hp2 -= damage;
        shedDamageSoFar += damage;
        if (hp2 > 0f && shedEvery > 0f && shedDamageSoFar >= shedEvery)
        {
            shedDamageSoFar = 0f;
            SpawnShed(point);
        }
        agitationPulse = Mathf.Min(1f, agitationPulse + 0.3f);
        if (hp2 <= 0f)
        {
            phase = 3;
            if (Inventory.Instance) Inventory.Instance.ClearCheckpoint();   // he's beaten: deaths no longer take items away
            stateTime = 0f;
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            PlayAt(transformSound, "Growth/growth_burst", 0, ballCenter, 1f, 0.5f);
            PlayAt(deflateSound, "Valve/steam_stop", 0, ballCenter, 1f, 0.6f);
            Splash(ballCenter, Vector3.up, 80);
            ShakeNear(ballCenter, 20f, 0.8f);
            if (ballCollider) Destroy(ballCollider.gameObject);
            foreach (ShedTentacle st in sheds) if (st) st.Shrivel();
            if (explodeZombiesOnDeath) StartCoroutine(ExplodeAllZombies(ballCenter));
            StopMusic(musicFadeOut);
            onDefeated?.Invoke();
        }
    }

    // His death takes the arena's zombies with him: the hanging ones that have come down (thrown, shot or knocked off).
    // Ones still on their ropes, and zombies that were never hanging, are left alone. Nearest bursts first.
    IEnumerator ExplodeAllZombies(Vector3 from)
    {
        var list = new List<ZombieAI>();
        foreach (ZombieAI z in ZombieAI.All)
        {
            if (!z || !z.enabled || !z.Body) continue;
            HangingZombie hz = z.GetComponent<HangingZombie>();
            if (!hz || hz.IsHanging) continue;   // never a hanging zombie, or still up on its rope
            list.Add(z);
        }
        list.Sort((a, b) => Vector3.Distance(from, a.transform.position).CompareTo(Vector3.Distance(from, b.transform.position)));
        float waited = 0f;
        foreach (ZombieAI z in list)
        {
            float due = Vector3.Distance(from, z.transform.position) * zombieBurstDelay + Random.Range(0f, 0.1f);
            while (waited < due) { waited += Time.deltaTime; yield return null; }
            if (!z || !z.enabled || !z.Body) continue;
            // burst from inside: bits fly every way
            Vector3 hips = z.Body.Hips ? z.Body.Hips.position : z.transform.position + Vector3.up;
            z.BlowApart(hips + Random.insideUnitSphere * 0.3f - Vector3.up * 0.4f, 5f);
        }
    }

    // Beaten: the ball shivers and deflates, spurting ichor, then his body drops as a ragdoll.
    void Beaten(float dt)
    {
        spikeAmount = Mathf.MoveTowards(spikeAmount, 0f, dt * 3f);
        swell = 0f;
        EaseArmsBack(dt);
        float e = Smooth(stateTime / Mathf.Max(0.1f, deflateTime));
        ballVel = Vector3.Lerp(ballVel, Vector3.zero, dt * 4f);
        radiusNow = Mathf.Lerp(ballRadius, 0.35f, e);
        float shiver = (1f - e) * 0.06f * radiusNow;
        ballCenter = groundPos + Vector3.up * Mathf.Max(radiusNow, 0.5f) + Random.insideUnitSphere * shiver;
        churn += churnSpeed * (1f - e) * dt;
        if (tentacles)
        {
            tentacles.agitation = 1f - e;
            if (tentacles.Hub) tentacles.Hub.localScale = hubRestScale * Mathf.Lerp(ballGrowth, 1f, e);
        }
        ShapeBall(1f - e);
        if (Time.time >= nextDeflateSplash)
        {
            nextDeflateSplash = Time.time + 0.15f;
            Splash(ballCenter + Random.onUnitSphere * radiusNow, Random.onUnitSphere + Vector3.up, 10);
        }
        if (e >= 1f) Ragdoll();
    }

    // Turns his body into a ragdoll built from the humanoid bones.
    void Ragdoll()
    {
        phase = 4;
        DropItem();
        limp = false;
        if (tentacles)
        {
            for (int k = 0; k < tentacles.Count; k++) tentacles.SetReach(k, 0f, Vector3.zero, Vector3.zero);
            tentacles.agitation = 0f;
            tentacles.swayAmount *= 0.4f;   // they settle, barely moving
            tentacles.speed *= 0.3f;
        }
        agent.enabled = false;
        if (!animator || !animator.isHuman) return;

        float s = bodyLength / 1.7f;   // size compared to a normal person
        Rigidbody hips = Part(HumanBodyBones.Hips, HumanBodyBones.Spine, null, 0.5f, 12f, s);
        Rigidbody spine = Part(HumanBodyBones.Spine, HumanBodyBones.Chest, hips, 0.45f, 10f, s);
        Rigidbody chest = Part(HumanBodyBones.Chest, HumanBodyBones.Neck, spine ? spine : hips, 0.45f, 10f, s);
        Rigidbody top = chest ? chest : spine ? spine : hips;
        Part(HumanBodyBones.Head, HumanBodyBones.LastBone, top, 0f, 5f, s);
        Rigidbody la = Part(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, top, 0.22f, 3f, s);
        Part(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, la, 0.2f, 2f, s);
        Rigidbody ra = Part(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, top, 0.22f, 3f, s);
        Part(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, ra, 0.2f, 2f, s);
        Rigidbody ll = Part(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, hips, 0.2f, 7f, s);
        Part(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, ll, 0.18f, 4f, s);
        Rigidbody rl = Part(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, hips, 0.2f, 7f, s);
        Part(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, rl, 0.18f, 4f, s);

        // don't let the corpse shove the player around
        foreach (Rigidbody rb in ragdoll)
        {
            if (cc) foreach (Collider c in rb.GetComponents<Collider>()) Physics.IgnoreCollision(c, cc);
            rb.linearVelocity = Vector3.up * 0.5f;
        }
    }

    // One ragdoll piece: a capsule from this bone to the next, joined to its parent piece.
    Rigidbody Part(HumanBodyBones bone, HumanBodyBones toward, Rigidbody parent, float thickness, float mass, float size)
    {
        Transform b = animator.GetBoneTransform(bone);
        if (!b) return null;
        Transform end = toward != HumanBodyBones.LastBone ? animator.GetBoneTransform(toward) : null;
        float scale = Mathf.Max(0.0001f, b.lossyScale.x);

        Rigidbody rb = b.gameObject.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.linearDamping = 0.3f;
        rb.angularDamping = 0.8f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        if (end)
        {
            Vector3 along = end.position - b.position;
            float len = along.magnitude;
            Vector3 local = b.InverseTransformDirection(along);
            int axis = Mathf.Abs(local.x) > Mathf.Abs(local.y) ? (Mathf.Abs(local.x) > Mathf.Abs(local.z) ? 0 : 2) : (Mathf.Abs(local.y) > Mathf.Abs(local.z) ? 1 : 2);
            CapsuleCollider cap = b.gameObject.AddComponent<CapsuleCollider>();
            cap.direction = axis;
            cap.radius = Mathf.Max(0.04f * size, len * thickness) / scale;
            cap.height = len / scale + cap.radius * 2f;
            cap.center = b.InverseTransformPoint(b.position + along * 0.5f);
        }
        else
        {
            SphereCollider sph = b.gameObject.AddComponent<SphereCollider>();
            sph.radius = 0.12f * size / scale;
            sph.center = b.InverseTransformPoint(b.position + Vector3.up * 0.08f * size);
        }

        if (parent)
        {
            CharacterJoint j = b.gameObject.AddComponent<CharacterJoint>();
            j.connectedBody = parent;
            j.enableProjection = true;
            j.lowTwistLimit = new SoftJointLimit { limit = -30f };
            j.highTwistLimit = new SoftJointLimit { limit = 30f };
            j.swing1Limit = new SoftJointLimit { limit = 45f };
            j.swing2Limit = new SoftJointLimit { limit = 30f };
        }
        ragdoll.Add(rb);
        return rb;
    }

    // =====================================================================
    // Music
    // =====================================================================

    AudioSource MusicSource()
    {
        // on its own object, so the muffling only touches the music
        if (!musicObject)
        {
            musicObject = new GameObject("Boss Music");
            musicObject.transform.SetParent(transform, false);
            bossMusic = musicObject.AddComponent<BossMusic>();
        }
        return bossMusic.NewSource(loopMusic);
    }

    // Starts the fight song (fading in). Call it from a trigger if Music On Start is off.
    public void StartMusic()
    {
        AudioClip clip = phase >= 2 && phase2Music ? phase2Music : fightMusic;
        if (!clip) { Debug.LogWarning($"BossAI '{name}': no Fight Music assigned, so nothing plays.", this); return; }
        CrossfadeTo(clip, musicFadeIn);
    }

    public void StopMusic(float fade)
    {
        if (musicFade != null) StopCoroutine(musicFade);
        musicFade = StartCoroutine(FadeMusic(null, fade));
    }

    void CrossfadeTo(AudioClip clip, float fade)
    {
        if (!musicA) return;
        if (musicA.isPlaying && musicA.clip == clip) return;
        if (musicFade != null) StopCoroutine(musicFade);
        musicFade = StartCoroutine(FadeMusic(clip, fade));
    }

    IEnumerator FadeMusic(AudioClip next, float fade)
    {
        // the old song fades out on A while the new one fades in on B, then they swap
        AudioSource from = musicA, to = musicB;
        if (next)
        {
            to.clip = next;
            to.loop = loopMusic;
            bossMusic.SetLevel(to, 0f);
            to.Play();
        }
        float startVol = bossMusic.GetLevel(from);
        float t = 0f;
        while (t < 1f)
        {
            t = fade > 0f ? Mathf.Min(1f, t + Time.unscaledDeltaTime / fade) : 1f;
            bossMusic.SetLevel(from, startVol * (1f - t));
            if (next) bossMusic.SetLevel(to, musicVolume * t);
            yield return null;
        }
        from.Stop();
        if (next) { musicA = to; musicB = from; }
        musicFade = null;
    }

    // =====================================================================
    // Holding the player
    // =====================================================================

    void StartHold(Reacher r)
    {
        holding = r;
        foreach (Reacher o in reachers) if (o != r) o.active = false;   // the others pull back
        foreach (GameObject b in r.boxes) if (b) Destroy(b);
        r.boxes.Clear();
        SetState(State.Holding);
        holdRoutine = StartCoroutine(Hold(r));
    }

    IEnumerator Hold(Reacher r)
    {
        if (knockdown) knockdown.BeginHold();
        if (cc) cc.enabled = false;
        PlayAt(grabSound, "Growth/growth_throb", 0, player.position, 1f, 1f);
        if (rumble) rumble.Shake(0.5f, 0.8f, 0.4f);

        float floor = GroundY(player.position + Vector3.up * 0.5f, player.position.y);
        float ceiling = CeilingY(floor);
        float topY = Mathf.Min(floor + liftHeight + waistHeight, ceiling - 0.9f);
        topY = Mathf.Max(topY, floor + waistHeight + 0.8f);
        float slamY = floor + waistHeight * 0.75f;

        Vector3 Front(float side, float y) =>
            Flat(transform.position) + transform.forward * 2.4f + transform.right * side * 1.3f + Vector3.up * y;

        // lift
        Vector3 from = PlayerChest();
        yield return MoveHeld(r, from, Front(0f, topY), 1.1f, false, 0f);

        // slam a few times, left and right
        float side = Random.value < 0.5f ? -1f : 1f;
        for (int s = 0; s < slams; s++)
        {
            yield return MoveHeld(r, r.target, Front(side, slamY), 0.22f, true, 0f);
            SlamImpact();
            if (health && health.IsDead) { ReleasePlayer(false); yield break; }
            yield return MoveHeld(r, r.target, r.target, 0.3f, false, 0.6f);   // squeeze on the floor for a moment
            side = -side;
            if (s < slams - 1) yield return MoveHeld(r, r.target, Front(side * 0.5f, topY), 0.6f, false, 0f);
        }

        // wind up behind him, then whip forward and let go
        yield return MoveHeld(r, r.target, Flat(transform.position) - transform.forward * 0.6f + transform.right * side * 1.5f + Vector3.up * topY, 0.5f, false, 0f);
        Vector3 releaseAt = Front(0f, Mathf.Min(topY, floor + waistHeight + 1.6f));
        yield return MoveHeld(r, r.target, releaseAt, 0.18f, true, 0f);
        PlayAt(throwSound, "Growth/growth_inject", 0, player.position, 0.6f, 0.8f);

        Vector3 vel = transform.forward * throwSpeed + Vector3.up * throwUpSpeed;
        holding = null;
        r.active = false;   // the tentacle pulls back home
        yield return Fly(vel);

        if (knockdown) knockdown.EndHold();
        if (health && !health.IsDead) health.TakeDamage(throwDamage);
        if (knockdown) knockdown.TryKnockDown(transform.position, 0);
        if (rumble) rumble.Shake(0.9f, 0.6f, 0.4f);
        holdRoutine = null;
        SetState(State.Recover);
    }

    // Moves the tentacle tip (and the player in it) from a to b, keeping the view on the boss.
    IEnumerator MoveHeld(Reacher r, Vector3 a, Vector3 b, float time, bool accelerate, float squeeze)
    {
        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.01f, time));
            float e = accelerate ? t * t : Smooth(t);
            Vector3 p = Vector3.Lerp(a, b, e);
            if (squeeze > 0f) p += Random.insideUnitSphere * 0.03f * squeeze;   // trembling grip
            r.target = p;
            r.bend = Vector3.up * 0.8f + transform.right * 0.4f;
            r.weight = 1f;
            tentacles.SetReach(r.i, 1f, p, r.bend);
            player.position = p - Vector3.up * waistHeight;

            // look at him, swinging with the motion
            if (look)
            {
                if (head) look.FaceTowards(head.position);
                Vector3 toHead = (head ? head.position : transform.position + Vector3.up * 2f) - cam.position;
                float pitch = -Mathf.Atan2(toHead.y, Flat(toHead).magnitude) * Mathf.Rad2Deg;
                float sway = Mathf.Sin(Time.time * 3.1f) * 6f;
                float jitter = (Mathf.PerlinNoise(Time.time * 18f, 0.3f) - 0.5f) * 4f * (accelerate ? 3f : 1f);
                look.externalPosOffset = Vector3.zero;
                look.externalRotOffset = new Vector3(pitch * 0.8f + jitter, 0f, sway + jitter);
            }
            yield return null;
        }
    }

    void SlamImpact()
    {
        if (health) health.TakeDamage(slamDamage);
        PlayAt(slamSound, "Enforcer/enforcer_step_", 8, player.position, 1f, 0.9f);
        if (look) look.AddShake(1.2f, Vector3.down, false);
        if (rumble) rumble.Shake(1f, 0.8f, 0.3f);
        agitationPulse = 1f;
    }

    // Thrown: fly until landing, tumbling a little.
    IEnumerator Fly(Vector3 vel)
    {
        if (cc) cc.enabled = true;
        float t = 0f;
        float roll = Random.value < 0.5f ? -1f : 1f;
        while (t < 3f)
        {
            float dt = Time.deltaTime;
            t += dt;
            vel.y -= 20f * dt;
            if (cc) cc.Move(vel * dt);
            else player.position += vel * dt;
            if (look) look.externalRotOffset = new Vector3(-20f * Mathf.Min(1f, t * 3f), 0f, roll * 25f * Mathf.Min(1f, t * 2f));
            if (t > 0.15f && ((cc && cc.isGrounded) || (!cc && vel.y < 0f))) break;
            yield return null;
        }
    }

    // Lets go of the player where they are (dead, or the boss was switched off).
    void ReleasePlayer(bool instant)
    {
        if (holdRoutine != null) { StopCoroutine(holdRoutine); holdRoutine = null; }
        if (player)
        {
            float floor = GroundY(player.position + Vector3.up * 0.5f, player.position.y);
            Vector3 p = player.position;
            p.y = floor + 0.05f;
            player.position = p;
        }
        if (cc) cc.enabled = true;
        if (knockdown) knockdown.EndHold();
        if (holding != null) holding.active = false;
        holding = null;
        if (!instant) SetState(State.Recover);
    }

    // =====================================================================
    // Helpers
    // =====================================================================

    // Floor height under a point, ignoring the player and the boss.
    float GroundY(Vector3 from, float fallback)
    {
        float best = float.MinValue;
        foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (Mine(h.collider) || h.rigidbody) continue;   // the floor, not chunks, barrels or bodies lying on it
            if (h.point.y > best) best = h.point.y;
        }
        return best > float.MinValue ? best : fallback;
    }

    float CeilingY(float floor)
    {
        float best = floor + 50f;
        foreach (RaycastHit h in Physics.RaycastAll(player.position + Vector3.up * 0.5f, Vector3.up, 50f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (Mine(h.collider)) continue;
            if (h.point.y < best) best = h.point.y;
        }
        return best;
    }

    bool Mine(Collider c) => c.transform.IsChildOf(transform) || (player && c.transform.IsChildOf(player));

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }

    static Vector3 Cubic(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        float u = 1f - t;
        return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
    }

    // Own clip if set, otherwise a built-in one (a numbered set picks one at random).
    void PlayAt(AudioClip own, string builtIn, int setSize, Vector3 at, float vol, float pitch)
    {
        AudioClip c = own;
        if (!c && !string.IsNullOrEmpty(builtIn))
            c = Resources.Load<AudioClip>(setSize > 0 ? builtIn + Random.Range(1, setSize + 1) : builtIn);
        if (!c) return;
        var go = new GameObject("Boss Sound");
        go.transform.position = at;
        AudioSource a = go.AddComponent<AudioSource>();
        a.clip = c;
        a.spatialBlend = 1f;
        a.minDistance = 2f;
        a.maxDistance = 30f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.volume = vol * volume;
        a.pitch = pitch * Random.Range(0.93f, 1.07f);
        a.Play();
        Destroy(go, c.length / Mathf.Max(0.1f, a.pitch) + 0.2f);
    }

    void BuildIchor()
    {
        var go = new GameObject("Boss Ichor");
        ichor = go.AddComponent<ParticleSystem>();
        ichor.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule m = ichor.main;
        m.loop = false;
        m.playOnAwake = false;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
        m.gravityModifier = 1.6f;
        m.maxParticles = 800;
        m.startColor = ichorColor;
        ParticleSystem.EmissionModule em = ichor.emission;
        em.rateOverTime = 0f;
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (!sh) sh = Shader.Find("Sprites/Default");
        if (sh) r.material = new Material(sh) { color = Color.white };
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ichor.Play();
    }

    void Splash(Vector3 at, Vector3 normal, int count)
    {
        if (!ichor) return;
        var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        for (int k = 0; k < count; k++)
        {
            p.position = at;
            p.velocity = (normal + Random.insideUnitSphere * 0.9f).normalized * Random.Range(1.5f, 4.5f);
            ichor.Emit(p, 1);
        }
    }
}
