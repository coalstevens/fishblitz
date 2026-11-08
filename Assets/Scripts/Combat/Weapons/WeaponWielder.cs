using UnityEngine;

/// <summary>
/// Per-owner weapon runtime: charge state machine, cone narrowing, clip/cooldown
/// via <see cref="Reloader"/>, aim via <see cref="IAimProvider"/>, faction from
/// the owner's <see cref="FactionMember"/>. Contains no player-only code.
/// </summary>
[RequireComponent(typeof(Reloader))]
public class WeaponWielder : MonoBehaviour
{
    [Header("Weapon")]
    [Tooltip("Optional starting weapon. The player's is supplied by PlayerWeaponStateBinder from the inventory.")]
    [SerializeField] private WedgeBow _defaultWeapon;
    [SerializeField] private Transform _firePoint;
    [SerializeField] private float _projectileSpawnRadius = 1f;

    [Header("Behaviour")]
    [Tooltip("True: fire when the aim provider stops wanting to attack (player). False: fire once focused (AI).")]
    [SerializeField] private bool _fireOnRelease = true;
    [Tooltip("Only set on the player; enemies must never drive the player's state machine.")]
    [SerializeField] private bool _controlsPlayerState = false;

    [Header("Debug")]
    [SerializeField] private Logger _logger = new();

    private Reloader _reloader;
    private IAimProvider _aimProvider;
    private IAIWeaponControl _aiControl;
    private WedgeBowView _view;
    private FactionMember _factionMember;
    private IEnergyUser _energyUser;

    private bool _hasWeaponAssignment;
    private WedgeBow _weapon;
    private RangedWeaponItem.InstanceData _weaponData;
    private bool _isCharging;
    private float _currentAngle;
    private Vector2 _aimPoint;

    public event System.Action ShotFired;
    public bool IsReadyForShot => _weapon != null && _weaponData != null && CanFireNow();
    public RangedWeaponItem Weapon => _weapon;
    public RangedWeaponItem.InstanceData WeaponData => _weaponData;
    public bool IsCharging => _isCharging;
    public float CurrentAngle => _currentAngle;
    public Vector2 AimPoint => _aimPoint;
    public Transform FirePoint => _firePoint != null ? _firePoint : transform;
    public Faction Faction => _factionMember != null ? _factionMember.Faction : Faction.Neutral;

    private void Awake()
    {
        EnsureReferences();

        // An explicit empty assignment is authoritative too. A binder may run
        // before this Awake and intentionally unequip an empty inventory slot.
        if (!_hasWeaponAssignment && _defaultWeapon != null)
            SetWeapon(_defaultWeapon, _defaultWeapon.CreateInstanceData());
    }

    private void EnsureReferences()
    {
        if (_reloader == null)
            _reloader = GetComponent<Reloader>();

        if (_aimProvider == null)
            _aimProvider = GetComponent<IAimProvider>();

        if (_aiControl == null)
            _aiControl = GetComponent<IAIWeaponControl>();

        if (_view == null)
            _view = GetComponent<WedgeBowView>();

        if (_factionMember == null)
            _factionMember = GetComponentInParent<FactionMember>();

        if (_energyUser == null)
            _energyUser = GetComponentInParent<IEnergyUser>();

        if (_aimProvider == null)
            Debug.LogError($"{nameof(WeaponWielder)} on {name} needs an {nameof(IAimProvider)}.", this);

        if (_firePoint == null)
            _firePoint = transform;
    }

    public void SetWeapon(WedgeBow weapon, RangedWeaponItem.InstanceData weaponData)
    {
        _hasWeaponAssignment = true;
        EnsureReferences();

        if (_isCharging)
            EndCharge();

        if (weapon == null || weaponData == null)
        {
            _weapon = null;
            _weaponData = null;
            _reloader.SetActiveWeapon(null, null);
            return;
        }

        _weapon = weapon;
        _weaponData = weaponData;
        _reloader.SetActiveWeapon(_weapon, _weaponData);
    }

    private void Update()
    {
        if (_weapon == null || _weaponData == null || _aimProvider == null)
            return;

        // Eligibility can change during a charge (pickup, wheelbarrow, UI,
        // action lock). Cancel rather than allowing a release shot through it.
        if (!_aimProvider.CanUseWeapon)
        {
            if (_isCharging)
                EndCharge();
            return;
        }

        if (!_aimProvider.TryGetAimPoint(out _aimPoint))
        {
            if (_isCharging)
                EndCharge();
            return;
        }

        // Only pivot the visual while the weapon is actually in use, so an idle
        // bow doesn't chase the cursor around the player.
        if (_isCharging || _aimProvider.WantsToAttack)
            _view?.SetAim(_aimPoint);

        if (!_isCharging)
        {
            if (!_aimProvider.WantsToAttack)
                return;

            if (!CanFireNow())
                return;

            StartCharge();
            return;
        }

        if (!_aimProvider.WantsToAttack && !_fireOnRelease)
        {
            EndCharge();
            return;
        }

        UpdateAngle();

        bool shouldFire = _fireOnRelease
            ? !_aimProvider.WantsToAttack
            : Mathf.Abs(_currentAngle - GetTargetAngle()) <= 0.01f;

        if (shouldFire && (_fireOnRelease || _aiControl == null || _aiControl.CanReleaseShot))
            Fire();
    }

    private bool CanFireNow()
    {
        if (_weaponData.IsReloading.Value || _weaponData.IsCoolingDown.Value)
            return false;

        if (_weapon.EnergyCost > 0 && _energyUser != null && !_energyUser.CanSpend(_weapon.EnergyCost))
            return false;

        return true;
    }

    private void StartCharge()
    {
        // Moving-charge weapons otherwise stay in Idle/Crouched. Attacking must
        // expose the player even when the weapon allows movement while charging.
        if (_controlsPlayerState && PlayerState.Instance != null
            && PlayerState.Instance.Current.Value == PlayerStates.Crouched)
            PlayerState.Instance.TransitionTo(PlayerStates.Idle);

        _isCharging = true;
        _currentAngle = _weapon.WideAngleDegrees;
        _view?.ShowWedge();
        _view?.UpdateWedge(_currentAngle);

        if (_controlsPlayerState && !_weapon.AllowMovementWhileCharging && PlayerState.Instance != null)
            PlayerState.Instance.TransitionTo(PlayerStates.BowCharging);

        _logger.Info("Weapon charging started");
    }

    private void UpdateAngle()
    {
        float targetAngle = GetTargetAngle();

        if (_currentAngle > targetAngle + 0.001f)
        {
            float rate = _weapon.WideAngleDegrees / Mathf.Max(0.0001f, _weapon.FocusTimeSecs);
            _currentAngle = Mathf.MoveTowards(_currentAngle, targetAngle, rate * Time.deltaTime);
        }
        else if (_currentAngle < targetAngle - 0.001f)
        {
            float rate = _weapon.WideAngleDegrees / Mathf.Max(0.0001f, _weapon.UnfocusTimeSecs);
            _currentAngle = Mathf.MoveTowards(_currentAngle, targetAngle, rate * Time.deltaTime);
        }
        else
        {
            _currentAngle = targetAngle;
        }

        _view?.UpdateWedge(_currentAngle);
    }

    private float GetTargetAngle()
    {
        return _aimProvider.IsStationary
            ? _weapon.FocusedAngleDegrees
            : _weapon.MovementAngleDegrees;
    }

    private void Fire()
    {
        Vector2 spawnCenter = FirePoint.position;
        Vector2 baseDirection = (_aimPoint - spawnCenter).normalized;

        if (baseDirection.sqrMagnitude <= 0.0001f)
            baseDirection = Vector2.right;

        float baseAngle = Mathf.Atan2(baseDirection.y, baseDirection.x) * Mathf.Rad2Deg;
        float randomOffset = Random.Range(-_currentAngle * 0.5f, _currentAngle * 0.5f);
        float fireAngle = (baseAngle + randomOffset) * Mathf.Deg2Rad;
        Vector2 fireDirection = new Vector2(Mathf.Cos(fireAngle), Mathf.Sin(fireAngle));
        Vector2 spawnPosition = spawnCenter + fireDirection * _projectileSpawnRadius;

        Damage damage = new Damage(
            _weapon.Damage,
            Faction,
            _weapon.KnockbackMode,
            _weapon.KnockbackForce,
            fireDirection);

        ProjectileEmitter.Fire(_weapon.ProjectilePrefab, spawnPosition, fireDirection, damage,
            _weapon.ProjectileSpeedMultiplier);

        _weaponData.RecordShot();
        if (_weapon.EnergyCost > 0)
            _energyUser?.Spend(_weapon.EnergyCost);

        _logger.Info($"Weapon fired with angle {_currentAngle:F1}°");
        EndCharge();
        ShotFired?.Invoke();
    }

    private void OnDisable() => EndCharge();

    /// <summary>Cancel without firing; usable by tactical AI and reset owners.</summary>
    public void CancelCharge() => EndCharge();

    private void EndCharge()
    {
        if (!_isCharging)
            return;

        _isCharging = false;
        _currentAngle = 0f;
        _view?.HideWedge();

        if (_controlsPlayerState
            && PlayerState.Instance != null
            && PlayerState.Instance.Current.Value == PlayerStates.BowCharging)
        {
            PlayerState.Instance.TransitionTo(PlayerStates.Idle);
        }
    }

    public void AbortCharge()
    {
        if (!_controlsPlayerState)
            return;

        EndCharge();
    }
}
