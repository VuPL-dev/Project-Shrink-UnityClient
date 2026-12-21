using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ProjectShrink.AI;

/// <summary>
/// Bộ điều khiển nhân vật phản hồi tức thì (0.00s delay) & Tối ưu hóa hiệu năng chống lag (Zero GC Allocation):
/// - Giữ nguyên tốc độ Animation và độ nhạy 0.00s delay, chỉ giảm nhẹ tốc độ di chuyển (walkSpeed = 0.36f, runSpeed = 0.72f).
/// - Tự động cộng thêm +25 Sát Thương và mở rộng Tầm Đánh khi trang bị [Giáo Gai Độc], +18 Sát Thương khi cầm [Búa Đá].
/// - Hỗ trợ khóa điều khiển tạm thời (IsInputLockedByUI) khi đang mở Puzzle hoặc chạy Cutscene Ending.
/// </summary>
public class PlayerController : MonoBehaviour
{
    public static bool IsInputLockedByUI = false;

    [Header("1. Tốc Độ Di Chuyển & Chiến Đấu")]
    public float walkSpeed = 0.36f;
    public float runSpeed = 0.72f;
    public float rotationSpeed = 35f;
    public float baseAttackDamage = 15f;
    [Tooltip("Hệ số tỷ lệ thế giới cho các map có kích thước phòng lớn (VD: room7 = 3.6x, các map chuẩn = 1.0x)")]
    public float worldScaleMultiplier = 1.0f;
    private static readonly Vector3 DefaultBaseLocalScale = new Vector3(0.03841332f, 0.037831157f, 0.04288886f);

    [Header("2. Nhảy & Mặt Sàn")]
    public float jumpForce = 0.84f;
    public float gravity = -9.81f;
    public bool lockToGroundY = true;
    public float groundY = 0.08f;
    [Tooltip("Độ cao trần tối đa (chân nhân vật) - dùng cho Map 2 đường ống & nội thất để không nhảy xuyên trần")]
    public float ceilingY = float.MaxValue;

    [Header("3. Giới Hạn Phòng (Không Cho Ra Khỏi Phòng)")]
    public bool limitToRoom = true;
    public bool overrideRoomBounds = false;
    public bool useCustomRoomBounds { get => overrideRoomBounds; set => overrideRoomBounds = value; }
    public float minX = 1.32f;
    public float maxX = 1.98f;
    public float minZ = -0.75f;
    public float maxZ = 1.88f;

    [Header("4. Va Chạm Vật Thể (Collision)")]
    public bool checkCollisions = true;
    public float playerRadius = 0.025f;
    public float playerHeight = 0.068f;
    public float minEnemySeparation = 0.085f;
    public LayerMask collisionMask = ~0;

    [Header("5. Tham Chiếu")]
    public Animator animator;
    public Transform cameraTransform;

    [Header("6. Né Đòn (Dodge)")]
    public bool isDodging = false;
    public float dodgeDuration = 0.45f;
    private float lastDodgeTime = -10f;
    private float footstepTimer = 0f;
    private float ladderStepTimer = 0f;
    private float airborneStartTime = -10f;

    [Header("7. Tầm Đánh Quái (Attack Range)")]
    public float bareHandHitRange = 0.30f;
    public float hammerHitRange = 0.38f;
    public float spearHitRange = 0.48f;
    public float attackTargetAssistExtra = 0.12f;
    public float maxVerticalHitDiff = 0.42f;

    private CharacterController characterController;
    private Vector3 currentMoveVelocity = Vector3.zero;
    private float verticalVelocity = 0f;
    private bool isGrounded = true;
    private bool isClimbingLadder = false;
    public bool IsGrounded => isGrounded;
    public bool IsOnLadder => isClimbingLadder;
    private bool isAttacking = false;
    private float attackStartTime = -10f;
    private float currentAttackMoveCancelTime = 0.20f;
    private string currentAnimState = "Idle";

    // Bộ đệm tĩnh chống tạo rác bộ nhớ (Zero GC Allocation) khi quét va chạm vật lý mỗi frame
    private static readonly RaycastHit[] sphereCastHits = new RaycastHit[12];
    private static readonly Collider[] solidOverlapHits = new Collider[12];
    private static readonly Collider[] attackOverlapHits = new Collider[16];

    // Cache sẵn mã băm (Hash ID) của Animator để tăng tốc độ CPU tối đa
    private static readonly int HashSpeed = Animator.StringToHash("Speed");
    private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");
    private static readonly int HashIdle = Animator.StringToHash("Idle");
    private static readonly int HashWalk = Animator.StringToHash("walk");
    private static readonly int HashRunning = Animator.StringToHash("running");
    private static readonly int HashPunching = Animator.StringToHash("punching");
    private static readonly int HashHook = Animator.StringToHash("Hook");
    private static readonly int HashKick = Animator.StringToHash("kick");
    private static readonly int HashKick2 = Animator.StringToHash("kick_2");
    private static readonly int HashKick3 = Animator.StringToHash("kick_3");
    private static readonly int HashFlyingKickTrig = Animator.StringToHash("flyingkick");
    private static readonly int HashFlyingKickState = Animator.StringToHash("Flying_kick");
    private static readonly int HashJumpState = Animator.StringToHash("Jump");
    private static readonly int HashJumpTrig = Animator.StringToHash("jump");

    public static PlayerController Instance { get; private set; }
    public static void SetActiveInstance(PlayerController pc) { Instance = pc; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticInputLock()
    {
        IsInputLockedByUI = false;
    }

    void Awake()
    {
        IsInputLockedByUI = false;
        GameAudioManager.EnsureInstance();

        if (animator == null) animator = GetComponentInChildren<Animator>();
        bool existingIsCarried = (Instance != null && Instance != this && Instance.gameObject.scene.name == "DontDestroyOnLoad");
        if (!existingIsCarried && (animator != null || Instance == null))
        {
            Instance = this;
        }

        if (animator == null && transform.name.ToLower().Contains("walk"))
        {
            enabled = false;
            return;
        }
    }

    void Start()
    {
        if (!enabled) return;

        if (animator == null) animator = GetComponentInChildren<Animator>();
        bool existingIsCarried = (Instance != null && Instance != this && Instance.gameObject.scene.name == "DontDestroyOnLoad");
        if (!existingIsCarried && (animator != null || Instance == null))
        {
            Instance = this;
        }

        Application.targetFrameRate = 120;
        QualitySettings.vSyncCount = 0;

        PlayerHealth ph = GetComponent<PlayerHealth>();
        if (ph == null) ph = gameObject.AddComponent<PlayerHealth>();
        ph.enabled = true;
        ph.showHealthUI = true;

        InventoryManager inv = GetComponent<InventoryManager>();
        if (inv == null) inv = gameObject.AddComponent<InventoryManager>();
        inv.enabled = true;

        walkSpeed = 0.36f;
        runSpeed = 0.72f;
        if (jumpForce > 1.05f || jumpForce <= 0.1f) jumpForce = 0.84f;
        if (rotationSpeed < 30f) rotationSpeed = 35f;

        string activeSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (!overrideRoomBounds && (activeSceneName == "SampleScene" || activeSceneName == "Map1"))
        {
            minX = 1.32f;
            maxX = 1.98f;
            minZ = -0.75f;
            maxZ = 1.888f;
        }
        float initScale = Mathf.Max(0.25f, worldScaleMultiplier);
        playerRadius = 0.025f * initScale;
        playerHeight = 0.068f * initScale;
        minEnemySeparation = 0.085f * initScale;

        if (animator == null)
            animator = GetComponent<Animator>();
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        characterController = GetComponent<CharacterController>();

        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.updateMode = AnimatorUpdateMode.Normal;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.speed = 1.35f;
        }

        if (lockToGroundY && !overrideRoomBounds)
            groundY = transform.position.y;

        if (PlayerHealth.usedAntidote)
        {
            TransformToOriginalSize(false);
        }
    }

    public bool IsGiantRestored { get; private set; } = false;
    private float giantScaleMultiplier = 1f;
    private const float RestoredGiantMultiplier = 2.15f;
    private Coroutine giantTransformCoroutine;
    private float baseCapsuleHeight = -1f;
    private float baseCapsuleRadius = -1f;
    private Vector3 baseCapsuleCenter;
    private bool hasCachedColliderDefaults = false;

    public Vector3 GetBaseShrunkScale()
    {
        return DefaultBaseLocalScale * Mathf.Max(0.25f, worldScaleMultiplier);
    }

    private void CacheColliderDefaultsIfNeeded()
    {
        if (hasCachedColliderDefaults) return;
        hasCachedColliderDefaults = true;
        var cc = GetComponent<CharacterController>();
        if (cc != null)
        {
            baseCapsuleHeight = cc.height;
            baseCapsuleRadius = cc.radius;
            baseCapsuleCenter = cc.center;
            return;
        }
        var cap = GetComponent<CapsuleCollider>();
        if (cap != null)
        {
            baseCapsuleHeight = cap.height;
            baseCapsuleRadius = cap.radius;
            baseCapsuleCenter = cap.center;
        }
    }

    private void ApplyColliderAndBoundsForScale(float totalMul)
    {
        playerRadius = 0.025f * totalMul;
        playerHeight = 0.068f * totalMul;
        minEnemySeparation = 0.085f * totalMul;

        CacheColliderDefaultsIfNeeded();
        if (baseCapsuleHeight > 0f)
        {
            float ratio = Mathf.Max(1f, giantScaleMultiplier);
            var cc = GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.height = baseCapsuleHeight * ratio;
                cc.radius = baseCapsuleRadius * ratio;
                cc.center = new Vector3(baseCapsuleCenter.x, baseCapsuleCenter.y * ratio, baseCapsuleCenter.z);
            }
            var cap = GetComponent<CapsuleCollider>();
            if (cap != null)
            {
                cap.height = baseCapsuleHeight * ratio;
                cap.radius = baseCapsuleRadius * ratio;
                cap.center = new Vector3(baseCapsuleCenter.x, baseCapsuleCenter.y * ratio, baseCapsuleCenter.z);
            }
        }
    }

    public void ApplyWorldScale(float multiplier)
    {
        worldScaleMultiplier = Mathf.Max(0.25f, multiplier);
        if (PlayerHealth.usedAntidote)
        {
            IsGiantRestored = true;
            giantScaleMultiplier = RestoredGiantMultiplier;
        }
        else
        {
            IsGiantRestored = false;
            giantScaleMultiplier = 1f;
        }

        float totalMul = worldScaleMultiplier * giantScaleMultiplier;
        transform.localScale = DefaultBaseLocalScale * totalMul;
        ApplyColliderAndBoundsForScale(totalMul);
    }

    /// <summary>
    /// Biến đổi nhân vật hóa lớn trở về kích thước nguyên bản khi uống Thuốc Giải Độc Hóa Lớn:
    /// Cập nhật mượt localScale, bán kính/chiều cao va chạm (collider) và giữ chân bám đúng mặt sàn.
    /// </summary>
    public void TransformToOriginalSize(bool animated = true)
    {
        IsGiantRestored = true;
        if (giantTransformCoroutine != null)
        {
            StopCoroutine(giantTransformCoroutine);
            giantTransformCoroutine = null;
        }

        if (!animated || !gameObject.activeInHierarchy)
        {
            giantScaleMultiplier = RestoredGiantMultiplier;
            float totalMul = worldScaleMultiplier * giantScaleMultiplier;
            transform.localScale = DefaultBaseLocalScale * totalMul;
            ApplyColliderAndBoundsForScale(totalMul);
            return;
        }

        giantTransformCoroutine = StartCoroutine(TransformToOriginalSizeCoroutine());
    }

    private System.Collections.IEnumerator TransformToOriginalSizeCoroutine()
    {
        float startMul = giantScaleMultiplier;
        float targetMul = RestoredGiantMultiplier;
        float duration = 1.15f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float smooth = Mathf.SmoothStep(0f, 1f, t);
            float pulse = 1f + Mathf.Sin(elapsed * 16f) * 0.04f * (1f - t);

            giantScaleMultiplier = Mathf.Lerp(startMul, targetMul, smooth);
            float totalMul = worldScaleMultiplier * giantScaleMultiplier;
            transform.localScale = DefaultBaseLocalScale * (totalMul * pulse);
            ApplyColliderAndBoundsForScale(totalMul);

            if (lockToGroundY && transform.position.y < groundY)
            {
                Vector3 pos = transform.position;
                pos.y = groundY;
                transform.position = pos;
            }
            yield return null;
        }

        giantScaleMultiplier = targetMul;
        float finalMul = worldScaleMultiplier * giantScaleMultiplier;
        transform.localScale = DefaultBaseLocalScale * finalMul;
        ApplyColliderAndBoundsForScale(finalMul);
        giantTransformCoroutine = null;
    }

    public void ForceIdleState()
    {
        CancelInvoke(nameof(ResetAttackState));
        isAttacking = false;
        currentMoveVelocity = Vector3.zero;
        if (animator != null)
        {
            animator.SetFloat(HashSpeed, 0f);
            if (currentAnimState != "Idle")
            {
                currentAnimState = "Idle";
                animator.speed = 1.15f;
                animator.Play(HashIdle, 0, 0f);
                animator.Update(0f);
            }
        }
    }

    void Update()
    {
        if (IsInputLockedByUI)
        {
            ForceIdleState();
            return;
        }

        int tutLock = Map1QuestManager.ActiveTutorialStepLock;

        // 1. Đọc phím di chuyển (trong phần Hướng dẫn Map 1 chỉ cho phép đúng phím đang hướng dẫn)
        float h = 0f;
        float v = 0f;
        if (tutLock >= 0)
        {
            if (tutLock == 0 && InputCompat.GetKey(KeyCode.A)) h = -1f;
            else if (tutLock == 1 && InputCompat.GetKey(KeyCode.D)) h = 1f;
            else if (tutLock == 2 && InputCompat.GetKey(KeyCode.W)) v = 1f;
            else if (tutLock == 3 && InputCompat.GetKey(KeyCode.S)) v = -1f;
        }
        else
        {
            if (InputCompat.GetKey(KeyCode.A) || InputCompat.GetKey(KeyCode.LeftArrow)) h -= 1f;
            if (InputCompat.GetKey(KeyCode.D) || InputCompat.GetKey(KeyCode.RightArrow)) h += 1f;

            if (InputCompat.GetKey(KeyCode.S) || InputCompat.GetKey(KeyCode.DownArrow)) v -= 1f;
            if (InputCompat.GetKey(KeyCode.W) || InputCompat.GetKey(KeyCode.UpArrow)) v += 1f;

            if (h == 0f) h = InputCompat.GetAxisRaw("Horizontal");
            if (v == 0f) v = InputCompat.GetAxisRaw("Vertical");
        }

        bool hasMoveInput = (h * h + v * v) > 0.001f;

        // 2. Xử lý kỹ năng chiến đấu
        HandleDedicatedAttacks();

        // 3. Cho phép phím di chuyển ngắt phần thu hồi đòn đánh ngay sau khi đòn đã tung ra (0.20s)
        if (isAttacking && hasMoveInput && (Time.time - attackStartTime) >= currentAttackMoveCancelTime)
        {
            CancelInvoke(nameof(ResetAttackState));
            isAttacking = false;
            currentAnimState = "";
        }

        Vector3 camForward = Vector3.forward;
        Vector3 camRight = Vector3.right;

        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        if (cameraTransform != null)
        {
            camForward = cameraTransform.forward;
            camForward.y = 0f;
            camForward.Normalize();

            camRight = cameraTransform.right;
            camRight.y = 0f;
            camRight.Normalize();
        }

        Vector3 moveDir = (camRight * h + camForward * v).normalized;
        bool isMoving = moveDir.sqrMagnitude > 0.001f && !isAttacking;
        bool isRunning = isMoving && tutLock < 0 && (InputCompat.GetKey(KeyCode.LeftShift) || InputCompat.GetKey(KeyCode.RightShift));

        if (tutLock < 0 && (InputCompat.GetKeyDown(KeyCode.LeftShift) || InputCompat.GetKeyDown(KeyCode.RightShift)) && Time.time >= lastDodgeTime + 0.85f)
        {
            isDodging = true;
            lastDodgeTime = Time.time;
            GameAudioManager.PlayDodge();
        }
        if (isDodging && Time.time - lastDodgeTime > dodgeDuration)
        {
            isDodging = false;
        }

        if (isMoving && isGrounded && Time.time >= footstepTimer)
        {
            footstepTimer = Time.time + (isRunning ? 0.24f : 0.37f);
            GameAudioManager.PlayFootstep(isRunning);
            if (isRunning)
            {
                SoundEmitter.EmitSound(transform.position, SoundEmitter.SoundType.Footstep, 1.0f);
            }
        }

        float scaleMul = Mathf.Max(0.25f, worldScaleMultiplier);
        float speed = (isRunning ? runSpeed : walkSpeed) * scaleMul;

        if (isMoving)
        {
            Quaternion targetRot = Quaternion.LookRotation(moveDir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, 2400f * Time.deltaTime);

            currentMoveVelocity = moveDir * speed;
            Vector3 moveStep = currentMoveVelocity * Time.deltaTime;

            if (characterController != null && characterController.enabled)
            {
                characterController.Move(moveStep);
            }
            else
            {
                if (checkCollisions)
                {
                    moveStep = ComputeCollisionSafeMoveStep(moveDir, speed, moveStep);
                }

                transform.position += moveStep;
            }

            // Canh chỉnh va chạm: Ngăn người chơi đi xuyên qua thân quái vật hoặc đứng đè lên quái
            for (int i = 0; i < EnemyAI.ActiveEnemies.Count; i++)
            {
                EnemyAI enemy = EnemyAI.ActiveEnemies[i];
                if (enemy == null || enemy.currentHealth <= 0f) continue;
                Vector3 toEnemy = enemy.transform.position - transform.position;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;
                float reqSep = minEnemySeparation + enemy.bodySeparationBonus;
                if (dist < reqSep && dist > 0.0001f)
                {
                    Vector3 push = (transform.position - enemy.transform.position).normalized * (reqSep - dist);
                    transform.position += push;
                }
            }
        }
        else
        {
            currentMoveVelocity = Vector3.zero;
        }

        // Cơ chế Leo Thang (Ladder Climbing)
        LadderClimbable nearbyLadder = LadderClimbable.GetNearbyLadder(transform.position, 0.16f);
        bool isOnLadder = false;

        if (tutLock < 0 && nearbyLadder != null)
        {
            float climbInput = 0f;
            if (InputCompat.GetKey(KeyCode.W) || InputCompat.GetKey(KeyCode.UpArrow)) climbInput += 1f;
            if (InputCompat.GetKey(KeyCode.S) || InputCompat.GetKey(KeyCode.DownArrow)) climbInput -= 1f;

            if (Mathf.Abs(climbInput) > 0.01f)
            {
                isOnLadder = true;
                isGrounded = false;
                verticalVelocity = 0f;
                Vector3 p = transform.position;
                p.y = Mathf.Clamp(p.y + climbInput * 0.34f * Time.deltaTime, groundY, nearbyLadder.topY + 0.06f);
                transform.position = p;
                if (Time.time >= ladderStepTimer)
                {
                    ladderStepTimer = Time.time + 0.28f;
                    GameAudioManager.PlayLadderStep();
                }
            }
            else if (transform.position.y > groundY + 0.02f && transform.position.y <= nearbyLadder.topY + 0.06f)
            {
                isOnLadder = true;
                isGrounded = false;
                verticalVelocity = 0f;
            }
        }
        isClimbingLadder = isOnLadder;

        // Nhảy (Space) - độ cao nhảy thấp vừa tầm người thu nhỏ, dứt khoát không lơ lửng
        if ((tutLock < 0 || tutLock == 4) && InputCompat.GetKeyDown(KeyCode.Space) && (isGrounded || isOnLadder) && !isAttacking)
        {
            verticalVelocity = Mathf.Clamp(jumpForce, 0.58f, 0.94f) * Mathf.Sqrt(scaleMul);
            isGrounded = false;
            isOnLadder = false;
            isClimbingLadder = false;
            airborneStartTime = Time.time;
            GameAudioManager.PlayJump(IsGiantRestored);

            if (animator != null)
            {
                animator.ResetTrigger(HashJumpTrig);
                animator.ResetTrigger(HashJumpState);
                animator.SetBool(HashIsGrounded, false);
                animator.speed = 1.90f;
                if (animator.HasState(0, HashJumpState))
                {
                    // Bỏ qua phần khụy gối lấy đà đầu clip Mixamo (~18%) và blend mượt sang tư thế bật nhảy
                    animator.CrossFadeInFixedTime(HashJumpState, 0.05f, 0, 0.18f);
                }
                else
                {
                    animator.SetTrigger(HashJumpTrig);
                    animator.SetTrigger(HashJumpState);
                }
                currentAnimState = "Jump";
            }
        }

        // Trọng lực & Giữ mặt sàn
        if (!isOnLadder)
        {
            if (!isGrounded)
            {
                verticalVelocity += (gravity * 1.12f) * Mathf.Lerp(1f, scaleMul, 0.55f) * Time.deltaTime;
                Vector3 vMove = new Vector3(0f, verticalVelocity * Time.deltaTime, 0f);

                if (characterController != null && characterController.enabled)
                {
                    characterController.Move(vMove);
                    if (characterController.isGrounded || transform.position.y <= groundY)
                    {
                        if (verticalVelocity < -0.55f && Time.time - airborneStartTime >= 0.22f)
                            GameAudioManager.PlayLand(Mathf.Abs(verticalVelocity), IsGiantRestored);
                        verticalVelocity = 0f;
                        isGrounded = true;
                    }
                }
                else
                {
                    transform.position += vMove;
                    if (transform.position.y <= groundY)
                    {
                        if (verticalVelocity < -0.55f && Time.time - airborneStartTime >= 0.22f)
                            GameAudioManager.PlayLand(Mathf.Abs(verticalVelocity), IsGiantRestored);
                        Vector3 p = transform.position;
                        p.y = groundY;
                        transform.position = p;
                        verticalVelocity = 0f;
                        isGrounded = true;
                    }
                }
            }
            else if (lockToGroundY && (characterController == null || !characterController.enabled))
            {
                Vector3 p = transform.position;
                p.y = groundY;
                transform.position = p;
            }
        }

        if (transform.position.y > ceilingY)
        {
            Vector3 pc = transform.position;
            pc.y = ceilingY;
            transform.position = pc;
            if (verticalVelocity > 0f) verticalVelocity = 0f;
        }

        if (checkCollisions && (characterController == null || !characterController.enabled))
        {
            ResolveSolidObstacleOverlaps();
        }

        if (limitToRoom)
        {
            Vector3 p = transform.position;
            p.x = Mathf.Clamp(p.x, minX, maxX);
            p.z = Mathf.Clamp(p.z, minZ, maxZ);
            transform.position = p;
        }

        if (animator != null)
        {
            animator.SetBool(HashIsGrounded, isGrounded);

            if (!isAttacking)
            {
                float targetAnimSpeed = !isMoving ? 0f : (isRunning ? 2f : 1f);
                animator.SetFloat(HashSpeed, targetAnimSpeed);

                if (!isGrounded)
                {
                    if (currentAnimState != "Jump" && animator.HasState(0, HashJumpState))
                    {
                        animator.speed = 1.55f;
                        animator.CrossFadeInFixedTime(HashJumpState, 0.06f, 0, 0.20f);
                        currentAnimState = "Jump";
                    }
                    return;
                }

                bool wasJumping = currentAnimState == "Jump";
                string desiredState = !isMoving ? "Idle" : (isRunning ? "running" : "walk");
                if (desiredState != currentAnimState)
                {
                    currentAnimState = desiredState;
                    if (desiredState == "walk")
                    {
                        animator.speed = 1.50f;
                        if (wasJumping) animator.CrossFadeInFixedTime(HashWalk, 0.08f, 0, 0.25f);
                        else
                        {
                            animator.Play(HashWalk, 0, 0.30f);
                            animator.Update(0f);
                        }
                    }
                    else if (desiredState == "running")
                    {
                        animator.speed = 1.35f;
                        if (wasJumping) animator.CrossFadeInFixedTime(HashRunning, 0.08f, 0, 0.20f);
                        else
                        {
                            animator.Play(HashRunning, 0, 0.24f);
                            animator.Update(0f);
                        }
                    }
                    else
                    {
                        animator.speed = 1.15f;
                        if (wasJumping) animator.CrossFadeInFixedTime(HashIdle, 0.10f, 0, 0f);
                        else
                        {
                            animator.Play(HashIdle, 0, 0f);
                            animator.Update(0f);
                        }
                    }
                }
                else if (desiredState == "walk")
                {
                    AnimatorStateInfo stInfo = animator.GetCurrentAnimatorStateInfo(0);
                    if (stInfo.normalizedTime >= 0.96f)
                    {
                        animator.Play(HashWalk, 0, 0.28f);
                        animator.Update(0f);
                    }
                }
            }
        }
    }

    Vector3 ComputeCollisionSafeMoveStep(Vector3 moveDir, float speed, Vector3 moveStep)
    {
        float scaleMul = Mathf.Max(0.25f, worldScaleMultiplier);
        float radius = Mathf.Max(0.01f, playerRadius);
        float skinWidth = 0.004f * scaleMul;
        float footClearance = 0.010f * scaleMul;

        Vector3 simPos = transform.position;
        Vector3 remaining = moveStep;
        Vector3 totalSafeMove = Vector3.zero;
        Transform myRoot = transform.root;

        // Xử lý tối đa 2 nhịp trượt tường/góc để chặn 100% cả va chạm trực diện (W/A/S/D) lẫn va chạm chéo
        for (int iter = 0; iter < 2; iter++)
        {
            float remLen = remaining.magnitude;
            if (remLen <= 1e-6f) break;

            Vector3 dir = remaining / remLen;
            Vector3 pBottom = simPos + Vector3.up * (radius + footClearance);
            Vector3 pTop = simPos + Vector3.up * Mathf.Max(radius + footClearance + 0.005f * scaleMul, playerHeight - radius * 0.30f);

            int hitCount = Physics.CapsuleCastNonAlloc(
                pBottom, pTop, radius, dir, sphereCastHits, remLen + skinWidth,
                collisionMask, QueryTriggerInteraction.Ignore);

            int bestIdx = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = sphereCastHits[i];
                if (h.collider == null || h.collider.isTrigger) continue;
                if (h.collider.transform.root == myRoot) continue;
                // Bỏ qua mặt sàn dưới chân hoặc mặt trần
                if (Mathf.Abs(h.normal.y) > 0.55f) continue;
                if (h.collider.bounds.max.y <= simPos.y + footClearance) continue;

                Vector3 horizN = new Vector3(h.normal.x, 0f, h.normal.z);
                if (horizN.sqrMagnitude < 0.0001f) continue;
                if (Vector3.Dot(dir, horizN.normalized) >= -0.001f) continue;

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                totalSafeMove += remaining;
                break;
            }

            RaycastHit hit = sphereCastHits[bestIdx];
            float safeDist = Mathf.Max(0f, hit.distance - skinWidth);
            Vector3 safePart = dir * safeDist;
            totalSafeMove += safePart;
            simPos += safePart;

            float leftover = Mathf.Max(0f, remLen - safeDist);
            if (leftover <= 1e-6f) break;

            Vector3 wallNormal = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
            Vector3 slideVec = Vector3.ProjectOnPlane(dir * leftover, wallNormal);

            // Nếu đâm thẳng vuông góc vào vật cản (slideVec ~ 0) thì dừng hẳn, TUYỆT ĐỐI không đi xuyên qua!
            if (slideVec.sqrMagnitude <= 1e-8f)
            {
                break;
            }

            remaining = slideVec;
        }

        return totalSafeMove;
    }

    private void ResolveSolidObstacleOverlaps()
    {
        float scaleMul = Mathf.Max(0.25f, worldScaleMultiplier);
        float radius = Mathf.Max(0.01f, playerRadius);
        float footClearance = 0.012f * scaleMul;

        Vector3 pos = transform.position;
        Vector3 pBottom = pos + Vector3.up * (radius + footClearance);
        Vector3 pTop = pos + Vector3.up * Mathf.Max(radius + footClearance + 0.005f * scaleMul, playerHeight - radius * 0.30f);

        int count = Physics.OverlapCapsuleNonAlloc(
            pBottom, pTop, radius, solidOverlapHits, collisionMask, QueryTriggerInteraction.Ignore);
        if (count <= 0) return;

        Transform myRoot = transform.root;
        bool moved = false;

        for (int i = 0; i < count; i++)
        {
            Collider col = solidOverlapHits[i];
            if (col == null || col.isTrigger || col.transform.root == myRoot) continue;
            // MeshCollider không lồi (concave) không hỗ trợ ClosestPoint -> sẽ trả về distSq = 0 và dịch chuyển nhân vật ra tận mép ngoài cả căn phòng!
            if (col is MeshCollider mc && !mc.convex) continue;

            Bounds b = col.bounds;
            if (b.max.y <= pos.y + footClearance) continue; // Mặt sàn dưới chân

            float sampleY = Mathf.Clamp(pos.y + playerHeight * 0.45f, b.min.y + 0.002f, b.max.y - 0.002f);
            Vector3 sample = new Vector3(pos.x, sampleY, pos.z);
            Vector3 closest = col.ClosestPoint(sample);
            Vector3 diff = sample - closest;
            diff.y = 0f;
            float distSq = diff.sqrMagnitude;

            if (distSq > 1e-9f)
            {
                float dist = Mathf.Sqrt(distSq);
                if (dist < radius)
                {
                    pos += (diff / dist) * (radius - dist + 0.001f * scaleMul);
                    moved = true;
                }
            }
            else
            {
                // Tâm nhân vật đã lọt hẳn vào trong khối BoxCollider -> đẩy ra theo cạnh ngang gần nhất
                float pushLeft = Mathf.Abs(pos.x - b.min.x);
                float pushRight = Mathf.Abs(b.max.x - pos.x);
                float pushBack = Mathf.Abs(pos.z - b.min.z);
                float pushFront = Mathf.Abs(b.max.z - pos.z);

                float minPush = Mathf.Min(Mathf.Min(pushLeft, pushRight), Mathf.Min(pushBack, pushFront));
                if (minPush > 0.22f * scaleMul) continue; // Chặn tuyệt đối không bao giờ đẩy/dịch chuyển văng sang góc khác
                float pad = radius + 0.003f * scaleMul;
                if (minPush == pushLeft) pos.x = b.min.x - pad;
                else if (minPush == pushRight) pos.x = b.max.x + pad;
                else if (minPush == pushBack) pos.z = b.min.z - pad;
                else pos.z = b.max.z + pad;
                moved = true;
            }
        }

        if (moved)
        {
            transform.position = pos;
        }
    }

    void HandleDedicatedAttacks()
    {
        if (!isGrounded) return;

        int tutLock = Map1QuestManager.ActiveTutorialStepLock;
        if (tutLock >= 0 && tutLock != 5) return;

        bool inventoryOrCraftOpen = InventoryManager.Instance != null && (InventoryManager.Instance.isInventoryOpen || InventoryManager.Instance.isCraftingOpen);
        bool anyModalOpen = inventoryOrCraftOpen
            || ProjectShrink.Shop.ShopNpcInteractable.IsAnyDialogueOpen
            || ProjectShrink.Shop.WalletHistoryAndExchangeUI.IsWalletOpen
            || (ProjectShrink.Shop.ShopManager.Instance != null && ProjectShrink.Shop.ShopManager.Instance.IsShopOpen)
            || ProjectShrink.UI.InGameSettingsMenu.IsMenuOpen;
        if (anyModalOpen) return;

        bool pickupPromptOpen = ItemPickup.ActivePromptItem != null;

        bool clickingPickupUI = false;
        if (pickupPromptOpen && InputCompat.GetMouseButtonDown(0))
        {
            Vector3 mp = InputCompat.MousePosition;
            Vector2 guiMousePos = new Vector2(mp.x, Screen.height - mp.y);
            if (ItemPickup.CurrentPromptRect.Contains(guiMousePos))
            {
                clickingPickupUI = true;
            }
        }

        // Phím E chỉ dùng để Tương Tác / Nhặt Đồ / NPC — tuyệt đối không kích hoạt tấn công ở phím E.
        // Phím O dành cho bảng Nhiệm Vụ, phím K dành cho Ví/Lịch sử; giữ đòn đánh ở J / Chuột trái, Chuột phải, L, U, I, F.
        if (InputCompat.GetKeyDown(KeyCode.J) || (!clickingPickupUI && InputCompat.GetMouseButtonDown(0)))
        {
            TriggerAttack(HashPunching, "punching", baseAttackDamage, 0.30f, 0.18f, 0.36f);
        }
        if (tutLock == 5) return;
        else if (InputCompat.GetMouseButtonDown(1))
        {
            TriggerAttack(HashHook, "Hook", baseAttackDamage, 0.32f, 0.20f, 0.40f);
        }
        else if (InputCompat.GetKeyDown(KeyCode.L))
        {
            TriggerAttack(HashKick, "kick", baseAttackDamage + 5f, 0.30f, 0.22f, 0.42f);
        }
        else if (InputCompat.GetKeyDown(KeyCode.U))
        {
            TriggerAttack(HashKick2, "kick_2", baseAttackDamage + 5f, 0.30f, 0.22f, 0.44f);
        }
        else if (InputCompat.GetKeyDown(KeyCode.I))
        {
            TriggerAttack(HashKick3, "kick_3", baseAttackDamage + 5f, 0.30f, 0.24f, 0.46f);
        }
        else if (InputCompat.GetKeyDown(KeyCode.F))
        {
            TriggerAttack(HashFlyingKickState, "Flying_kick", baseAttackDamage + 10f, 0.28f, 0.26f, 0.50f);
        }
    }

    void TriggerAttack(int stateHash, string stateName, float baseDamage, float normalizedStartOffset, float moveCancelTime, float fullDuration)
    {
        isAttacking = true;
        attackStartTime = Time.time;
        currentAttackMoveCancelTime = moveCancelTime;
        currentAnimState = stateName;

        bool spearEquipped = InventoryManager.Instance != null && InventoryManager.Instance.isSpearEquipped;
        bool hammerEquipped = InventoryManager.Instance != null && InventoryManager.Instance.isHammerEquipped;
        bool isFlyingKick = stateName == "Flying_kick";
        bool isKickOrHeavy = isFlyingKick || stateName.StartsWith("kick");

        if (isFlyingKick)
            GameAudioManager.PlayFlyingKick();
        else
            GameAudioManager.PlayAttackSwing(spearEquipped, hammerEquipped, isKickOrHeavy);

        SoundEmitter.EmitSound(transform.position, SoundEmitter.SoundType.CombatAction, 1.15f);

        float finalDamage = baseDamage;
        if (spearEquipped) finalDamage += InventoryManager.Instance.spearBonusDamage;
        else if (hammerEquipped) finalDamage += InventoryManager.Instance.hammerBonusDamage;

        float scaleMul = Mathf.Max(0.25f, worldScaleMultiplier);
        float baseHitRange = spearEquipped ? spearHitRange : (hammerEquipped ? hammerHitRange : bareHandHitRange);
        float actualHitRange = baseHitRange * scaleMul;
        float lookAndHitRange = (baseHitRange + attackTargetAssistExtra) * scaleMul;

        EnemyAI nearestEnemy = FindNearestAliveEnemy(lookAndHitRange);
        if (nearestEnemy != null)
        {
            Vector3 toEnemy = nearestEnemy.transform.position - transform.position;
            toEnemy.y = 0f;
            if (toEnemy.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(toEnemy.normalized);
            }
        }

        if (animator != null)
        {
            animator.ResetTrigger(HashPunching);
            animator.ResetTrigger(HashHook);
            animator.ResetTrigger(HashKick);
            animator.ResetTrigger(HashKick2);
            animator.ResetTrigger(HashKick3);
            animator.ResetTrigger(HashFlyingKickTrig);

            animator.speed = 1.55f;
            animator.Play(stateHash, 0, normalizedStartOffset);
            animator.Update(0f);
        }

        bool heavyHitSound = spearEquipped || hammerEquipped || isFlyingKick;
        StopAllCoroutines();
        StartCoroutine(DealDamageAfterDelay(0.04f, finalDamage, actualHitRange, heavyHitSound));

        CancelInvoke(nameof(ResetAttackState));
        Invoke(nameof(ResetAttackState), fullDuration);
    }

    EnemyAI FindNearestAliveEnemy(float maxDist)
    {
        EnemyAI best = null;
        float bestEffectiveDist = maxDist;
        Vector3 myPos = transform.position;

        float maxVert = maxVerticalHitDiff * Mathf.Max(0.25f, worldScaleMultiplier);

        List<EnemyAI> enemies = EnemyAI.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyAI e = enemies[i];
            if (e == null || e.currentHealth <= 0f) continue;
            if (Mathf.Abs(e.transform.position.y - myPos.y) > maxVert) continue;
            float dx = e.transform.position.x - myPos.x;
            float dz = e.transform.position.z - myPos.z;
            float rawDist = Mathf.Sqrt(dx * dx + dz * dz);
            float effectiveDist = Mathf.Max(0f, rawDist - e.hitRadiusBonus);
            if (effectiveDist <= bestEffectiveDist)
            {
                bestEffectiveDist = effectiveDist;
                best = e;
            }
        }
        return best;
    }

    IEnumerator DealDamageAfterDelay(float delay, float damage, float hitRange, bool heavyHitSound)
    {
        yield return new WaitForSeconds(delay);

        EnemyAI nearest = FindNearestAliveEnemy(hitRange);
        if (nearest != null)
        {
            GameAudioManager.PlayAttackHitEnemy(heavyHitSound);
            nearest.TakeDamage(damage);
            yield break;
        }

        float scaleMul = Mathf.Max(0.25f, worldScaleMultiplier);
        Vector3 hitCenter = transform.position + transform.forward * (hitRange * 0.45f) + Vector3.up * (0.04f * scaleMul);
        int hitCount = Physics.OverlapSphereNonAlloc(hitCenter, hitRange * 0.85f, attackOverlapHits, ~0, QueryTriggerInteraction.Collide);
        Transform myRoot = transform.root;
        for (int i = 0; i < hitCount; i++)
        {
            Collider col = attackOverlapHits[i];
            if (col == null || col.transform.root == myRoot) continue;

            EnemyAI enemy = col.GetComponent<EnemyAI>();
            if (enemy == null) enemy = col.GetComponentInParent<EnemyAI>();
            if (enemy != null)
            {
                GameAudioManager.PlayAttackHitEnemy(heavyHitSound);
                enemy.TakeDamage(damage);
                break;
            }
        }
    }

    void ResetAttackState()
    {
        isAttacking = false;
        currentAnimState = "";
        if (animator != null)
        {
            animator.speed = 1.0f;
        }
    }

    public void TeleportToLadderTop(LadderClimbable ladder)
    {
        if (ladder == null) return;
        Vector3 dest = ladder.hasPlatformLanding
            ? ladder.platformLandingPos
            : new Vector3(ladder.transform.position.x, ladder.bottomY + ladder.ladderHeight + 0.01f, ladder.transform.position.z);
        SafeTeleportTo(dest);
        GameAudioManager.PlayLadderStep();
        ItemPickup.ShowToast("🪜 Đã leo lên đỉnh kệ!");
    }

    public void TeleportToLadderBottom(LadderClimbable ladder)
    {
        if (ladder == null) return;
        Vector3 dest = new Vector3(ladder.transform.position.x, ladder.bottomY + 0.01f, ladder.transform.position.z)
                       - ladder.transform.forward * 0.08f;
        SafeTeleportTo(dest);
        GameAudioManager.PlayLadderStep();
        ItemPickup.ShowToast("🪜 Đã leo xuống chân thang!");
    }

    public void SafeTeleportTo(Vector3 targetPos)
    {
        verticalVelocity = 0f;
        currentMoveVelocity = Vector3.zero;
        isGrounded = true;
        if (characterController == null) characterController = GetComponent<CharacterController>();
        if (characterController != null)
        {
            characterController.enabled = false;
            transform.position = targetPos;
            characterController.enabled = true;
        }
        else
        {
            transform.position = targetPos;
        }
    }

    private static GUIStyle s_ladderHintStyle;

    void OnGUI()
    {
        if (IsInputLockedByUI) return;
        if (Event.current.type != EventType.Repaint) return;
        LadderClimbable ladder = LadderClimbable.GetNearbyLadder(transform.position, 0.16f);
        if (ladder != null && (InventoryManager.Instance == null || !InventoryManager.Instance.isInventoryOpen))
        {
            float uiScale = Mathf.Max(1f, Screen.height / 540f);
            Matrix4x4 prevM = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

            float vW = Screen.width / uiScale;
            float vH = Screen.height / uiScale;
            float hintW = 340f;
            float hintH = 30f;
            float hintX = (vW - hintW) * 0.5f;
            float hintY = vH - 120f;

            GUI.color = new Color(0.08f, 0.12f, 0.16f, 0.90f);
            GUI.DrawTexture(new Rect(hintX, hintY, hintW, hintH), Texture2D.whiteTexture);
            GUI.color = new Color(0.40f, 0.90f, 0.60f, 0.95f);
            GUI.Box(new Rect(hintX, hintY, hintW, hintH), "");
            GUI.color = Color.white;

            if (s_ladderHintStyle == null)
            {
                s_ladderHintStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontStyle = FontStyle.Bold,
                    fontSize = 13
                };
                s_ladderHintStyle.normal.textColor = new Color(1f, 0.92f, 0.40f);
            }
            GUI.Label(new Rect(hintX, hintY, hintW, hintH), "🪜 [W / Phím Lên] Leo Lên   |   [S / Phím Xuống] Leo Xuống", s_ladderHintStyle);

            GUI.matrix = prevM;
        }
    }
}
