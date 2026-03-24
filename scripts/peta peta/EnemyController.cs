using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class EnemyController : MonoBehaviour {
  [SerializeField] Transform player;
  Rigidbody2D enemyRB;
  SpriteRenderer sprite;
  Collider2D[] colliders;
  SpriteRenderer auraSR;
  bool _initialized;

  // Patrol is coroutine-driven. Temporary spawns perform one pass;
  // permanent spawns keep looping until despawned or switched to chase.
  Coroutine _singlePatrolRoutine;
  bool _keepActiveAfterPatrolThisSpawn;
  bool _chaseEnabledThisSpawn;
  bool _initialPatrolCompletedThisSpawn;

  [Header("Sprite Settings")]
  [Tooltip("Check this if your sprite faces LEFT by default.")]
  [SerializeField] bool spriteFacesLeftByDefault = true;

  [Header("Patrol Settings")]
  [Tooltip("Left boundary of patrol (optional if using distance-based patrol).")]
  [SerializeField] Transform leftEdge;
  [Tooltip("Right boundary of patrol (optional if using distance-based patrol).")]
  [SerializeField] Transform rightEdge;

  [Tooltip("If true, patrol uses leftEdge/rightEdge. If false, patrol uses distance from spawn position.")]
  [SerializeField] bool useEdgeTransforms = true;

  [Tooltip("Total patrol distance (from left to right) when not using edge transforms.")]
  [SerializeField] float patrolDistance = 6f;

  [Header("Movement parameters")]
  [Tooltip("Horizontal patrol speed.")]
  [SerializeField] float patrolSpeed = 2.5f;
  [Tooltip("How quickly Rigidbody velocity changes towards the desired patrol speed.")]
  [SerializeField] float acceleration = 12f;

  [Header("Chase Settings")]
  [Tooltip("When enabled, enemy will chase the player after it spawns.")]
  [SerializeField] bool chasePlayerOnSpawn = true;
  [Tooltip("If true, chase starts only for permanent spawns. If false, every spawn can chase.")]
  [SerializeField] bool chaseOnlyWhenPermanentSpawn = true;
  [Tooltip("Horizontal speed while chasing the player.")]
  [SerializeField] float chaseSpeed = 3.5f;
  [Tooltip("Horizontal distance where the enemy stops pushing toward the player.")]
  [SerializeField] float chaseStopDistance = 0.2f;
  [Tooltip("If true, chase starts/stops only while the player is inside this enemy's spawn-area X bounds.")]
  [SerializeField] bool restrictChaseToSpawnArea = true;
  [Tooltip("Optional extra horizontal padding added to the spawn-area chase bounds.")]
  [SerializeField] float chaseAreaPadding = 0f;
  [Tooltip("If true, player must also stay within a Y offset from this enemy's spawn position to keep chase active.")]
  [SerializeField] bool restrictChaseToSpawnY = true;
  [Tooltip("Maximum allowed vertical distance from spawn position while chasing.")]
  [SerializeField] float spawnAreaMaxYOffset = 6f;
  [Tooltip("Fallback half-width used when patrol bounds are unavailable.")]
  [SerializeField] float fallbackSpawnAreaHalfWidth = 3f;

  [Header("Detection Settings")]
  [Tooltip("Distance at which the enemy detects the player and starts chasing.")]
  [SerializeField] float detectionRange = 8f;
  [Tooltip("Extra distance beyond detectionRange required to stop chasing (hysteresis).")]
  [SerializeField] float stopChaseExtraRange = 1.5f;
  [Tooltip("How often to check detection distance (seconds).")]
  [SerializeField] float detectionCheckInterval = 0.12f;
  [Tooltip("If true, chase can continue even when the player exits the patrol bounds as long as detection is maintained.")]
  [SerializeField] bool allowChaseOutsideSpawnArea = true;

  [Header("Catch / Close Distance")]
  [Tooltip("How often (seconds) we check distance / player speed for close-behind & catch logic.")]
  [SerializeField] float proximityCheckInterval = 0.08f;
  [Tooltip("Distance where the enemy is considered 'very close' to the player.")]
  [SerializeField] float veryCloseDistance = 0.55f;
  [Tooltip("If true, player is caught when very close and not holding Shift (sprint).")]
  [SerializeField] bool catchIfPlayerNotSprinting = true;
  [Tooltip("Horizontal gap to maintain behind the player while very close.")]
  [SerializeField] float closeFollowOffsetX = 0.25f;
  [Tooltip("Extra horizontal acceleration used to keep the enemy stable behind the player when matching speed.")]
  [SerializeField] float closeFollowAcceleration = 25f;
  [Tooltip("Player is considered stopped if their horizontal speed stays under this value.")]
  [SerializeField] float playerStoppedSpeedThreshold = 0.06f;

  [Header("Idle Behaviour")]
  [Tooltip("Pause time at each patrol edge (0 = no pause).")]
  [SerializeField] float idleDuration = 0.25f;

  [Header("Optimization")]
  [Tooltip("Apply Rigidbody movement in FixedUpdate for smoother physics.")]
  [SerializeField] bool useFixedUpdateForMovement = true;

  // Cached patrol bounds
  float _patrolMinX;
  float _patrolMaxX;
  bool _hasPatrolBounds;
  bool _movingLeft = true;

  // Cached spawn-area bounds for chase gating
  float _spawnAreaMinX;
  float _spawnAreaMaxX;
  float _spawnAreaCenterY;
  bool _hasSpawnAreaBounds;

  // Spawn side is fixed (no randomization).

  float _idleTimer;
  float _desiredX;
  bool _isChasingPlayer;
  bool _isReturningToSpawn;

  // Detection state
  float _nextDetectionCheckTime;
  float _detectStartSqr;
  float _detectStopSqr;
  bool _playerDetected;

  // Spawn point cache for return-to-spawn
  Vector3 _spawnPoint;
  bool _hasSpawnPoint;

  // Close-behind/catch state (kept lightweight and checked on an interval)
  Rigidbody2D _playerRB;
  float _proximityTimer;
  bool _isVeryClose;
  bool _caughtTriggered;

  [Header("Idle Audio Settings")]
  [Tooltip("Looped audio clip to play.")]
  [SerializeField] AudioClip idleLoopClip;
  [Range(0f, 1f)] [SerializeField] float idleLoopVolume = 0.5f;
  [Tooltip("If true, audio plays continuously while enemy is active. If false, only plays during idle pauses at edges.")]
  [SerializeField] bool playAudioContinuously = true;
  [Tooltip("Seconds to fade in the audio.")]
  [SerializeField] float fadeInDuration = 0.5f;
  [Tooltip("Seconds to fade out the audio.")]
  [SerializeField] float fadeOutDuration = 0.5f;
  [Tooltip("Enable debug logs for audio.")]
  [SerializeField] bool debugAudio = false;

  // Audio source for idle loop
  AudioSource idleAudioSource;
  Coroutine idleFadeRoutine;
  bool _isAudioPlaying = false;

  [Header("Aura Settings")]
  [SerializeField] bool enableAura = true;
  [SerializeField] Color auraColor = new Color(1f, 0f, 0f, 0.35f);
  [SerializeField] float auraScale = 1.15f;
  [Tooltip("Relative sorting order offset for the aura (negative puts it behind).")]
  [SerializeField] int auraSortingOrderOffset = -1;

  // NOTE: Spawn/Respawn Settings removed.
  // Enemy spawning/respawning is now controlled externally (e.g., by a spawner script).

  [Header("Grounding/Spawn Stabilization")]
  [Tooltip("Prevents the enemy from immediately falling on spawn by snapping to ground and temporarily disabling vertical motion.")]
  [SerializeField] bool preventFallOnSpawn = true;
  [Tooltip("Layers considered ground when snapping on spawn.")]
  [SerializeField] LayerMask groundLayers = ~0;
  [Tooltip("Max distance to search below the spawn point for ground.")]
  [SerializeField] float groundSnapDistance = 3f;
  [Tooltip("Small offset to keep the collider slightly above ground after snapping.")]
  [SerializeField] float groundSkin = 0.02f;
  [Tooltip("Wait time before restoring gravity/constraints after spawn.")]
  [SerializeField] float settleDelay = 0.05f;
  [Tooltip("If true, freeze Y position during stabilization; otherwise, set gravityScale=0.")]
  [SerializeField] bool freezeUntilGrounded = true;

  bool spawnActive = false;

  void Awake(){
    InitializeIfNeeded();
  }

  void Start () {
    InitializeIfNeeded();

    // If an external spawner already triggered SpawnNow before Start,
    // keep the active state instead of forcing a despawn.
    if (spawnActive) return;

    SetEnemyActive(false);
  }

  void OnValidate(){
    detectionRange = Mathf.Max(0.1f, detectionRange);
    stopChaseExtraRange = Mathf.Max(0f, stopChaseExtraRange);
    detectionCheckInterval = Mathf.Max(0.02f, detectionCheckInterval);
    CacheDetectionRanges();
  }

  void InitializeIfNeeded(){
    if (_initialized) return;

    enemyRB = GetComponent<Rigidbody2D>();
    CacheComponents();
    if (player == null) TryResolvePlayer();
    EnsureAuraCreated();
    EnsureIdleAudioSource();
    CacheDetectionRanges();
    _initialized = true;
  }

  void TryResolvePlayer(){
    var p = GameObject.FindGameObjectWithTag("Player");
    if (p != null) player = p.transform;
    if (player == null) {
      var go = GameObject.Find("Player");
      if (go != null) player = go.transform;
    }
    if (player == null){
      var pm = FindObjectOfType<PlayerMovement>();
      if (pm != null) player = pm.transform;
    }
  }

  void Update () {
    if (!spawnActive) {
      if (enemyRB != null) enemyRB.velocity = new Vector2(0, enemyRB.velocity.y);
      return;
    }

    if (player == null) TryResolvePlayer();
    CachePlayerRBIfNeeded();

    UpdateDetectionState();
    UpdateChaseState();

    if (_isChasingPlayer){
      ChaseTick(Time.deltaTime);
      ClampToSpawnAreaIfNeeded();

      // Low-cost distance/speed checks on a timer (not every frame).
      ProximityAndCatchTick(Time.deltaTime);
    } else if (_isReturningToSpawn){
      ReturnToSpawnTick(Time.deltaTime);
      _isVeryClose = false;
    } else {
      _isVeryClose = false;
      BeginPatrolForCurrentState();
    }

    // Keep aura synced (required for RedAuraSurround-like visuals and sprite changes)
    SyncAura();

    // Update audio state (cheap and depends on current state).
    UpdateIdleAudio();
  }

  void FixedUpdate(){
    // Movement target comes from patrol/chase state.
    // We still apply Rigidbody smoothing here when enabled.
    if (!spawnActive) return;
    if (!useFixedUpdateForMovement) return;
    if (enemyRB == null) return;

    Vector2 current = enemyRB.velocity;
    Vector2 target = new Vector2(_desiredX, current.y);
    enemyRB.velocity = Vector2.MoveTowards(current, target, acceleration * Time.fixedDeltaTime);

    if (_isChasingPlayer){
      ClampToSpawnAreaIfNeeded();
    }
  }

  bool TryGetPatrolBounds(out float minX, out float maxX){
    // Edge-based bounds (legacy) OR distance-based bounds (new).
    if (useEdgeTransforms && leftEdge != null && rightEdge != null){
      minX = Mathf.Min(leftEdge.position.x, rightEdge.position.x);
      maxX = Mathf.Max(leftEdge.position.x, rightEdge.position.x);
      return true;
    }

    // Distance-based bounds around current position.
    float half = Mathf.Max(0f, patrolDistance) * 0.5f;
    minX = transform.position.x - half;
    maxX = transform.position.x + half;
    return half > 0.0001f;
  }

  void RefreshPatrolBoundsCache(){
    _hasPatrolBounds = TryGetPatrolBounds(out _patrolMinX, out _patrolMaxX);
  }

  void CacheDetectionRanges(){
    float start = Mathf.Max(0.01f, detectionRange);
    float stop = Mathf.Max(start, detectionRange + stopChaseExtraRange);

    _detectStartSqr = start * start;
    _detectStopSqr = stop * stop;
  }

  void PatrolTick(float dt){
    if (!_hasPatrolBounds) {
      _desiredX = 0f;
      return;
    }

    // Clamp within bounds in case physics pushed it outside
    Vector3 posClamp = transform.position;
    float clampedX = Mathf.Clamp(posClamp.x, _patrolMinX, _patrolMaxX);
    if (!Mathf.Approximately(posClamp.x, clampedX)){
      posClamp.x = clampedX;
      transform.position = posClamp;
    }

    // Optional pause at edges
    float x = transform.position.x;
    bool atLeft = x <= _patrolMinX + 0.001f;
    bool atRight = x >= _patrolMaxX - 0.001f;

    if ((_movingLeft && atLeft) || (!_movingLeft && atRight)){
      _desiredX = 0f;
      _idleTimer += dt;
      if (_idleTimer >= Mathf.Max(0f, idleDuration)){
        _idleTimer = 0f;
      }
      return;
    }

    _idleTimer = 0f;

    int dir = _movingLeft ? -1 : 1;
    FaceDirection(dir);

    if (enemyRB != null && useFixedUpdateForMovement){
      _desiredX = dir * patrolSpeed;
    } else {
      Vector3 pos = transform.position;
      pos.x += dir * patrolSpeed * dt;
      pos.x = Mathf.Clamp(pos.x, _patrolMinX, _patrolMaxX);
      transform.position = pos;
    }
  }

  void ChaseTick(float dt){
    if (player == null){
      StopHorizontalMotion();
      return;
    }

    bool clampToSpawnArea = restrictChaseToSpawnArea && !allowChaseOutsideSpawnArea && _hasSpawnAreaBounds;
    if (clampToSpawnArea && !IsInsideSpawnArea(player.position)){
      StopHorizontalMotion();
      return;
    }

    float deltaX = player.position.x - transform.position.x;
    if (Mathf.Abs(deltaX) > 0.001f){
      FaceDirection(deltaX < 0f ? -1 : 1);
    }

    // When very close, a separate routine will handle "stick behind + match speed".
    if (_isVeryClose) return;

    if (Mathf.Abs(deltaX) <= Mathf.Max(0f, chaseStopDistance)){
      StopHorizontalMotion();
      return;
    }

    int dir = deltaX < 0f ? -1 : 1;

    if (clampToSpawnArea){
      float minX = _spawnAreaMinX - Mathf.Max(0f, chaseAreaPadding);
      float maxX = _spawnAreaMaxX + Mathf.Max(0f, chaseAreaPadding);
      float x = transform.position.x;
      if ((dir < 0 && x <= minX + 0.001f) || (dir > 0 && x >= maxX - 0.001f)){
        StopHorizontalMotion();
        return;
      }
    }

    if (enemyRB != null && useFixedUpdateForMovement){
      _desiredX = dir * chaseSpeed;
    } else {
      Vector3 pos = transform.position;
      pos.x += dir * chaseSpeed * dt;
      if (clampToSpawnArea){
        float minX = _spawnAreaMinX - Mathf.Max(0f, chaseAreaPadding);
        float maxX = _spawnAreaMaxX + Mathf.Max(0f, chaseAreaPadding);
        pos.x = Mathf.Clamp(pos.x, minX, maxX);
      }
      transform.position = pos;
      _desiredX = 0f;
    }
  }

  void StartReturnToSpawn(){
    if (!_hasSpawnPoint){
      _isReturningToSpawn = false;
      return;
    }

    _isReturningToSpawn = true;
    StopPatrolRoutine();
  }

  void StopReturnToSpawn(){
    _isReturningToSpawn = false;
  }

  void ReturnToSpawnTick(float dt){
    if (!_hasSpawnPoint){
      _isReturningToSpawn = false;
      StopHorizontalMotion();
      return;
    }

    float deltaX = _spawnPoint.x - transform.position.x;
    float stopDist = Mathf.Max(0.05f, chaseStopDistance);
    if (Mathf.Abs(deltaX) <= stopDist){
      _isReturningToSpawn = false;
      StopHorizontalMotion();
      return;
    }

    int dir = deltaX < 0f ? -1 : 1;
    FaceDirection(dir);

    float speed = Mathf.Max(0f, chaseSpeed);
    if (enemyRB != null && useFixedUpdateForMovement){
      _desiredX = dir * speed;
    } else {
      Vector3 pos = transform.position;
      pos.x += dir * speed * dt;
      transform.position = pos;
      _desiredX = 0f;
    }
  }

  // ===== Spawning logic =====
  void CacheComponents(){
    if (sprite == null) {
      sprite = GetComponent<SpriteRenderer>();
      if (sprite == null) {
        var srs = GetComponentsInChildren<SpriteRenderer>(true);
        foreach (var sr in srs) {
          if (sr != null && sr.gameObject.name != "AuraSprite") { sprite = sr; break; }
        }
      }
    }
    if (colliders == null) colliders = GetComponentsInChildren<Collider2D>(includeInactive: true);
  }

  
  public void SpawnNow(){
    SpawnNow(false);
  }

  public void SpawnNow(bool keepActiveAfterPatrol){
    InitializeIfNeeded();
    _keepActiveAfterPatrolThisSpawn = keepActiveAfterPatrol;
    _chaseEnabledThisSpawn = chasePlayerOnSpawn && (!chaseOnlyWhenPermanentSpawn || keepActiveAfterPatrol);
    _initialPatrolCompletedThisSpawn = false;
    _isChasingPlayer = false;
    _isReturningToSpawn = false;
    _caughtTriggered = false;
    _isVeryClose = false;
    _proximityTimer = 0f;
    _playerDetected = false;
    _nextDetectionCheckTime = 0f;

    if (player == null) TryResolvePlayer();

    // Cache the spawn-area bounds for both patrol and chase this spawn.
    RefreshPatrolBoundsCache();
    CacheSpawnAreaBounds();

    // Choose spawn side: FIXED (no randomization).
    // Always spawn at LEFT edge and patrol once to the RIGHT edge.
    if (_hasPatrolBounds){
      const bool spawnAtLeft = true;

      float spawnX = spawnAtLeft ? _patrolMinX : _patrolMaxX;
      transform.position = new Vector3(spawnX, transform.position.y, transform.position.z);

      // If we spawned at left, move right. If we spawned at right, move left.
      _movingLeft = !spawnAtLeft;
    }

    _spawnPoint = transform.position;
    _hasSpawnPoint = true;

    SetEnemyActive(true);

    _idleTimer = 0f;
    _desiredX = 0f;
    _isAudioPlaying = false;

    if (enemyRB != null) enemyRB.velocity = Vector2.zero;
    if (preventFallOnSpawn) StartCoroutine(SpawnStabilize());

    StopPatrolRoutine();
    StopHorizontalMotion();
    BeginPatrolForCurrentState();

    Debug.Log("Enemy spawned!");
  }

  public void DespawnNow(){
    StopPatrolRoutine();
    _keepActiveAfterPatrolThisSpawn = false;
    _chaseEnabledThisSpawn = false;
    _initialPatrolCompletedThisSpawn = false;
    _isChasingPlayer = false;
    _isReturningToSpawn = false;
    _caughtTriggered = false;
    _isVeryClose = false;
    _proximityTimer = 0f;
    _playerDetected = false;
    _nextDetectionCheckTime = 0f;
    _hasSpawnPoint = false;

    SetEnemyActive(false);
    Debug.Log("Enemy despawned!");
  }

  void SetEnemyActive(bool active){
    spawnActive = active;
    if (sprite != null) sprite.enabled = active;
    if (auraSR != null) auraSR.enabled = active && enableAura;
    if (enemyRB != null) enemyRB.simulated = active;
    if (colliders != null){
      foreach (var c in colliders) if (c != null) c.enabled = active;
    }
    if (!active && enemyRB != null)
      enemyRB.velocity = new Vector2(0f, enemyRB.velocity.y);

    if (!active) {
      _isChasingPlayer = false;
      _isReturningToSpawn = false;
      _chaseEnabledThisSpawn = false;
      _initialPatrolCompletedThisSpawn = false;
      _playerDetected = false;
      _nextDetectionCheckTime = 0f;
      _hasSpawnPoint = false;
      StopIdleAudioImmediate();
      _isAudioPlaying = false;
      _desiredX = 0f;
      _idleTimer = 0f;
    }
  }

  void EnsureAuraCreated(){
    if (!enableAura) return;
    if (auraSR != null) return;
    var go = new GameObject("AuraSprite");
    go.transform.SetParent(transform, false);
    go.transform.localPosition = Vector3.zero;
    go.transform.localRotation = Quaternion.identity;
    go.transform.localScale = Vector3.one * auraScale;
    auraSR = go.AddComponent<SpriteRenderer>();
    if (sprite != null){
      auraSR.sprite = sprite.sprite;
      auraSR.sortingLayerID = sprite.sortingLayerID;
      auraSR.sortingOrder = sprite.sortingOrder + auraSortingOrderOffset;
    }
    auraSR.color = auraColor;
    auraSR.enabled = false;
  }

  void SyncAura(){
    if (!enableAura || auraSR == null || sprite == null) return;
    if (auraSR.sprite != sprite.sprite) auraSR.sprite = sprite.sprite;
    auraSR.sortingLayerID = sprite.sortingLayerID;
    auraSR.sortingOrder = sprite.sortingOrder + auraSortingOrderOffset;
    auraSR.color = auraColor;
    auraSR.transform.localScale = Vector3.one * auraScale;
  }

  // =================== IDLE AUDIO ===================
  void EnsureIdleAudioSource(){
    if (idleAudioSource == null){
      idleAudioSource = GetComponent<AudioSource>();
      if (idleAudioSource == null) {
        idleAudioSource = gameObject.AddComponent<AudioSource>();
      }
    }
    idleAudioSource.playOnAwake = false;
    idleAudioSource.loop = true;
    idleAudioSource.spatialBlend = 0f; // 2D audio
    idleAudioSource.volume = 0f;

    if (idleLoopClip != null) {
      idleAudioSource.clip = idleLoopClip;
    }

    if (debugAudio) {
      Debug.Log("[EnemyAudio] AudioSource initialized. Clip: " +
        (idleLoopClip != null ? idleLoopClip.name : "NULL - ASSIGN A CLIP!"));
    }
  }

  void UpdateIdleAudio(){
    if (!spawnActive) return;

    // Check if audio clip is assigned
    if (idleLoopClip == null) {
      if (debugAudio && Time.frameCount % 300 == 0) {
        Debug.LogWarning("[EnemyAudio] No audio clip assigned! Assign 'Idle Loop Clip' in Inspector.");
      }
      return;
    }

    bool shouldPlayAudio;

    if (playAudioContinuously) {
      shouldPlayAudio = true;
    } else {
      float x = transform.position.x;
      bool atEdge = _hasPatrolBounds && (x <= _patrolMinX || x >= _patrolMaxX);
      bool notMoving = Mathf.Approximately(_desiredX, 0f);
      shouldPlayAudio = atEdge && notMoving;
    }

    if (shouldPlayAudio && !_isAudioPlaying) {
      _isAudioPlaying = true;
      StartIdleAudio();
      if (debugAudio) Debug.Log("[EnemyAudio] Starting audio playback");
    }
    else if (!shouldPlayAudio && _isAudioPlaying) {
      _isAudioPlaying = false;
      FadeOutIdleAudio();
      if (debugAudio) Debug.Log("[EnemyAudio] Stopping audio playback");
    }
  }

  void StartIdleAudio(){
    if (idleLoopClip == null) {
      if (debugAudio) Debug.LogWarning("[EnemyAudio] Cannot start - no clip assigned!");
      return;
    }

    if (idleAudioSource == null) {
      EnsureIdleAudioSource();
    }

    if (idleAudioSource.clip != idleLoopClip) {
      idleAudioSource.clip = idleLoopClip;
    }

    if (!idleAudioSource.isPlaying) {
      idleAudioSource.Play();
      if (debugAudio) Debug.Log("[EnemyAudio] AudioSource.Play() called - clip: " + idleLoopClip.name);
    }

    StartIdleFade(idleLoopVolume, Mathf.Max(0.01f, fadeInDuration), false);
  }

  void FadeOutIdleAudio(){
    if (idleAudioSource == null) return;
    StartIdleFade(0f, Mathf.Max(0.01f, fadeOutDuration), true);
  }

  void StopIdleAudioImmediate(){
    if (idleAudioSource == null) return;

    if (idleFadeRoutine != null) {
      StopCoroutine(idleFadeRoutine);
      idleFadeRoutine = null;
    }

    idleAudioSource.Stop();
    idleAudioSource.volume = 0f;

    if (debugAudio) Debug.Log("[EnemyAudio] Audio stopped immediately");
  }

  void StartIdleFade(float toVolume, float duration, bool stopWhenDone){
    if (idleFadeRoutine != null) {
      StopCoroutine(idleFadeRoutine);
    }
    idleFadeRoutine = StartCoroutine(IdleFadeRoutine(toVolume, duration, stopWhenDone));
  }

  IEnumerator IdleFadeRoutine(float toVolume, float duration, bool stopWhenDone){
    if (idleAudioSource == null) yield break;

    float fromVolume = idleAudioSource.volume;

    if (debugAudio) {
      Debug.Log("[EnemyAudio] Fading from " + fromVolume.ToString("F2") +
        " to " + toVolume.ToString("F2") + " over " + duration.ToString("F2") + "s");
    }

    if (duration <= 0.01f){
      idleAudioSource.volume = toVolume;
      if (stopWhenDone && toVolume <= 0.001f) {
        idleAudioSource.Stop();
      }
      idleFadeRoutine = null;
      yield break;
    }

    float elapsed = 0f;
    while (elapsed < duration){
      elapsed += Time.deltaTime;
      float t = Mathf.Clamp01(elapsed / duration);
      idleAudioSource.volume = Mathf.Lerp(fromVolume, toVolume, t);
      yield return null;
    }

    idleAudioSource.volume = toVolume;

    if (stopWhenDone && toVolume <= 0.001f) {
      idleAudioSource.Stop();
      if (debugAudio) Debug.Log("[EnemyAudio] Fade complete, audio stopped");
    }

    idleFadeRoutine = null;
  }

  // =================== SINGLE PATROL ===================
  IEnumerator SinglePatrolRoutine(){
    // No patrol bounds => immediately despawn (keeps respawn loop intact)
    if (!_hasPatrolBounds){
      if (_keepActiveAfterPatrolThisSpawn){
        _singlePatrolRoutine = null;
        yield break;
      }
      DespawnNow();
      yield break;
    }

    if (idleDuration > 0f){
      _desiredX = 0f;
      yield return new WaitForSeconds(idleDuration);
    }

    // Patrol exactly once from the spawn side to the opposite side.
    float targetX = _movingLeft ? _patrolMinX : _patrolMaxX;

    while (spawnActive){
      float x = transform.position.x;

      // Stop condition depends on direction.
      if (!_movingLeft && x >= targetX - 0.001f) break; // moving right
      if (_movingLeft && x <= targetX + 0.001f) break;  // moving left

      PatrolTick(Time.deltaTime);
      yield return null;
    }

    _desiredX = 0f;

    if (idleDuration > 0f) yield return new WaitForSeconds(idleDuration);

    if (_keepActiveAfterPatrolThisSpawn){
      _initialPatrolCompletedThisSpawn = true;
      _singlePatrolRoutine = null;
      yield break;
    }

    DespawnNow();
  }

  IEnumerator LoopingPatrolRoutine(){
    if (!_hasPatrolBounds){
      _singlePatrolRoutine = null;
      yield break;
    }

    if (idleDuration > 0f){
      _desiredX = 0f;
      yield return new WaitForSeconds(idleDuration);
    }

    while (spawnActive){
      float x = transform.position.x;
      bool atLeft = x <= _patrolMinX + 0.001f;
      bool atRight = x >= _patrolMaxX - 0.001f;

      if ((_movingLeft && atLeft) || (!_movingLeft && atRight)){
        _desiredX = 0f;
        if (idleDuration > 0f) yield return new WaitForSeconds(idleDuration);
        _movingLeft = !_movingLeft;
        continue;
      }

      PatrolTick(Time.deltaTime);
      yield return null;
    }

    _desiredX = 0f;
    _singlePatrolRoutine = null;
  }

  // =================== SPAWN STABILIZATION ===================
  IEnumerator SpawnStabilize(){
    if (enemyRB == null) yield break;

    float originalGravity = enemyRB.gravityScale;
    var originalConstraints = enemyRB.constraints;

    Bounds b = GetMainColliderBounds();
    float halfHeight = b.extents.y;

    if (freezeUntilGrounded){
      enemyRB.constraints = originalConstraints | RigidbodyConstraints2D.FreezePositionY;
    } else {
      enemyRB.gravityScale = 0f;
    }

    float maxDist = Mathf.Max(0.1f, groundSnapDistance) + halfHeight + 0.5f;
    Vector2 rayOrigin = new Vector2(b.center.x, b.max.y + 0.1f);
    RaycastHit2D hit = Physics2D.Raycast(rayOrigin, Vector2.down, maxDist, groundLayers);
    if (hit.collider != null){
      float newY = hit.point.y + halfHeight + groundSkin;
      transform.position = new Vector3(transform.position.x, newY, transform.position.z);
      enemyRB.velocity = Vector2.zero;
    }

    yield return new WaitForSeconds(settleDelay);

    enemyRB.gravityScale = originalGravity;
    enemyRB.constraints = originalConstraints;
  }

  Bounds GetMainColliderBounds(){
    if (colliders != null && colliders.Length > 0){
      Bounds b = new Bounds(transform.position, Vector3.zero);
      bool inited = false;
      foreach (var c in colliders){
        if (c == null) continue;
        if (!inited){ b = c.bounds; inited = true; }
        else b.Encapsulate(c.bounds);
      }
      if (inited) return b;
    }
    var c2d = GetComponent<Collider2D>();
    if (c2d != null) return c2d.bounds;
    var sr = sprite != null ? sprite : GetComponent<SpriteRenderer>();
    if (sr != null) return sr.bounds;
    return new Bounds(transform.position, Vector3.one);
  }

  bool IsInsideSpawnArea(Vector3 worldPos){
    if (!IsInsideSpawnAreaX(worldPos.x))
      return false;

    if (!restrictChaseToSpawnY || !_hasSpawnAreaBounds)
      return true;

    return Mathf.Abs(worldPos.y - _spawnAreaCenterY) <= Mathf.Max(0.1f, spawnAreaMaxYOffset);
  }

  bool IsInsideSpawnAreaX(float worldX){
    if (!_hasSpawnAreaBounds) return true;
    float pad = Mathf.Max(0f, chaseAreaPadding);
    float minX = _spawnAreaMinX - pad;
    float maxX = _spawnAreaMaxX + pad;
    return worldX >= minX && worldX <= maxX;
  }

  void ClampToSpawnAreaIfNeeded(){
    if (!_isChasingPlayer || !restrictChaseToSpawnArea || allowChaseOutsideSpawnArea || !_hasSpawnAreaBounds)
      return;

    float pad = Mathf.Max(0f, chaseAreaPadding);
    float minX = _spawnAreaMinX - pad;
    float maxX = _spawnAreaMaxX + pad;

    if (enemyRB != null && enemyRB.simulated){
      Vector2 p = enemyRB.position;
      float clampedX = Mathf.Clamp(p.x, minX, maxX);
      if (!Mathf.Approximately(p.x, clampedX)){
        p.x = clampedX;
        enemyRB.position = p;
      }
      if ((clampedX <= minX + 0.001f && _desiredX < 0f) ||
          (clampedX >= maxX - 0.001f && _desiredX > 0f)){
        StopHorizontalMotion();
      }
      return;
    }

    Vector3 pos = transform.position;
    float clamped = Mathf.Clamp(pos.x, minX, maxX);
    if (!Mathf.Approximately(pos.x, clamped)){
      pos.x = clamped;
      transform.position = pos;
    }
    if ((clamped <= minX + 0.001f && _desiredX < 0f) ||
        (clamped >= maxX - 0.001f && _desiredX > 0f)){
      StopHorizontalMotion();
    }
  }

  void StopHorizontalMotion(){
    _desiredX = 0f;
    if (enemyRB != null){
      enemyRB.velocity = new Vector2(0f, enemyRB.velocity.y);
    }
  }

  void CachePlayerRBIfNeeded(){
    if (_playerRB != null) return;
    if (player == null) return;

    _playerRB = player.GetComponent<Rigidbody2D>();
    if (_playerRB == null){
      // Fallback: search on root (some rigs keep RB on parent)
      _playerRB = player.GetComponentInParent<Rigidbody2D>();
    }
  }

  void UpdateDetectionState(){
    if (player == null){
      _playerDetected = false;
      return;
    }

    float interval = Mathf.Max(0.02f, detectionCheckInterval);
    if (Time.time < _nextDetectionCheckTime)
      return;

    _nextDetectionCheckTime = Time.time + interval;

    bool insideSpawnArea = restrictChaseToSpawnArea && _hasSpawnAreaBounds && IsInsideSpawnArea(player.position);
    if (insideSpawnArea){
      _playerDetected = true;
      return;
    }

    if (restrictChaseToSpawnArea && !allowChaseOutsideSpawnArea && _hasSpawnAreaBounds){
      _playerDetected = false;
      return;
    }

    // Optional Y gating based on spawn height (keeps chase in the same vertical band).
    if (restrictChaseToSpawnY && _hasSpawnAreaBounds){
      float maxY = Mathf.Max(0.1f, spawnAreaMaxYOffset);
      if (Mathf.Abs(player.position.y - _spawnAreaCenterY) > maxY){
        _playerDetected = false;
        return;
      }
    }

    Vector2 toPlayer = (Vector2)player.position - (Vector2)transform.position;
    float distSqr = toPlayer.sqrMagnitude;

    if (!_playerDetected){
      if (distSqr <= _detectStartSqr)
        _playerDetected = true;
    } else {
      if (distSqr > _detectStopSqr)
        _playerDetected = false;
    }
  }

  void ProximityAndCatchTick(float dt){
    if (_caughtTriggered || player == null) return;

    _proximityTimer += dt;
    if (_proximityTimer < Mathf.Max(0.01f, proximityCheckInterval))
      return;

    float step = _proximityTimer;
    _proximityTimer = 0f;

    // Optimized distance check (squared magnitude)
    Vector2 ePos = enemyRB != null ? enemyRB.position : (Vector2)transform.position;
    Vector2 pPos = (Vector2)player.position;
    Vector2 d = pPos - ePos;
    float veryCloseSqr = veryCloseDistance * veryCloseDistance;
    _isVeryClose = d.sqrMagnitude <= veryCloseSqr;

    if (!_isVeryClose){
      return;
    }

    if (catchIfPlayerNotSprinting && !IsPlayerSprintingInput()){
      TriggerCaught();
      return;
    }

    // While very close: match the player's horizontal speed and sit just behind them.
    float playerVx = 0f;
    if (_playerRB != null) playerVx = _playerRB.velocity.x;

    // Determine which side is "behind" based on player's movement, otherwise based on relative position.
    int sign;
    if (Mathf.Abs(playerVx) > 0.001f) sign = playerVx > 0f ? 1 : -1;
    else sign = (pPos.x - ePos.x) >= 0f ? 1 : -1;

    float desiredEnemyX = pPos.x - sign * Mathf.Max(0f, closeFollowOffsetX);
    float err = desiredEnemyX - ePos.x;

    float targetVx = playerVx;
    // Small correction to keep the gap stable without jitter.
    targetVx += Mathf.Clamp(err * closeFollowAcceleration, -chaseSpeed, chaseSpeed);

    // Apply movement
    if (enemyRB != null && useFixedUpdateForMovement){
      _desiredX = targetVx;
    } else {
      Vector3 pos = transform.position;
      pos.x += targetVx * step;
      transform.position = pos;
      _desiredX = 0f;
    }

    // If player stops while very close => caught (no grace time).
    float absPlayerVx = Mathf.Abs(playerVx);
    if (absPlayerVx <= playerStoppedSpeedThreshold){
      TriggerCaught();
    }
  }

  bool IsPlayerSprintingInput(){
    return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
  }

  void TriggerCaught(){
    if (_caughtTriggered) return;
    _caughtTriggered = true;

    // Stop movement immediately to avoid overshoot/glitches.
    StopHorizontalMotion();

    // Prefer triggering through Touch so enemy-specific settings (useJumpscarePeta, override clip, etc)
    // are respected, without relying on physics enter events.
    var touch = GetComponent<Touch>();
    if (touch != null){
      touch.TriggerGameOverFromScript(player != null ? player.gameObject : null);
      return;
    }

    // Fallback: trigger jumpscare directly.
    JumpscarePeta.TriggerJumpscareGameOver(null);
  }

  void CacheSpawnAreaBounds(){
    _spawnAreaCenterY = transform.position.y;

    if (_hasPatrolBounds){
      _spawnAreaMinX = _patrolMinX;
      _spawnAreaMaxX = _patrolMaxX;
      _hasSpawnAreaBounds = true;
      return;
    }

    float halfWidth = Mathf.Max(0f, patrolDistance) * 0.5f;
    if (halfWidth <= 0.0001f){
      halfWidth = Mathf.Max(0.1f, fallbackSpawnAreaHalfWidth);
    }

    _spawnAreaMinX = transform.position.x - halfWidth;
    _spawnAreaMaxX = transform.position.x + halfWidth;
    _hasSpawnAreaBounds = true;
  }

  void UpdateChaseState(){
    bool shouldChase = ShouldChasePlayerNow();
    if (shouldChase == _isChasingPlayer)
      return;

    if (shouldChase){
      StopPatrolRoutine();
      StopReturnToSpawn();
      StopHorizontalMotion();
      FacePlayerImmediate();
      _idleTimer = 0f;
    } else if (_isChasingPlayer){
      PreparePatrolDirection();
      StopHorizontalMotion();
      StartReturnToSpawn();
    }

    _isChasingPlayer = shouldChase;
  }

  bool ShouldChasePlayerNow(){
    if (!_chaseEnabledThisSpawn || player == null)
      return false;

    return _playerDetected;
  }

  void BeginPatrolForCurrentState(){
    if (!spawnActive || _isChasingPlayer || _isReturningToSpawn || _singlePatrolRoutine != null)
      return;

    if (!_hasPatrolBounds){
      _desiredX = 0f;
      return;
    }

    PreparePatrolDirection();
    if (!_initialPatrolCompletedThisSpawn){
      _singlePatrolRoutine = StartCoroutine(SinglePatrolRoutine());
      return;
    }

    if (_keepActiveAfterPatrolThisSpawn){
      _singlePatrolRoutine = StartCoroutine(LoopingPatrolRoutine());
    }
  }

  void StopPatrolRoutine(){
    if (_singlePatrolRoutine == null)
      return;

    StopCoroutine(_singlePatrolRoutine);
    _singlePatrolRoutine = null;
  }

  void PreparePatrolDirection(){
    if (!_hasPatrolBounds)
      return;

    float x = transform.position.x;
    if (x <= _patrolMinX + 0.001f){
      _movingLeft = false;
      return;
    }

    if (x >= _patrolMaxX - 0.001f){
      _movingLeft = true;
      return;
    }

    if (Mathf.Abs(_desiredX) > 0.001f){
      _movingLeft = _desiredX < 0f;
    }
  }

  void FacePlayerImmediate(){
    if (player == null)
      return;

    float deltaX = player.position.x - transform.position.x;
    if (Mathf.Abs(deltaX) <= 0.001f)
      return;

    FaceDirection(deltaX < 0f ? -1 : 1);
  }

  void FaceDirection(int dir){
    if (dir == 0)
      return;

    var s = transform.localScale;
    float magX = Mathf.Abs(s.x);
    if (magX < 0.0001f) magX = 1f;

    int spriteDir = dir;
    if (spriteFacesLeftByDefault) spriteDir = -dir;

    s.x = magX * spriteDir;
    transform.localScale = s;
  }
}
