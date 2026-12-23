
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;
using System.Collections;

[RequireComponent(typeof(Grabbable))]
[RequireComponent(typeof(MagazineSocket))]
public class WeaponController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private WeaponData weaponData;
    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private WeaponRecoil recoil;
    [SerializeField] private BallisticsManager ballistics;

    [Header("Runtime Information")]
    [SerializeField] private int currentAmmo;
    [SerializeField] private bool chamberLoaded;
    [SerializeField] private bool isJammed;

    [Header("Debug")]
    [SerializeField] private bool debugLogs = true;

    private Grabbable grabbable;
    private MagazineSocket magazineSocket;

    private double nextShotTime;
    private int remainingBurstShots;
    private bool previousTriggerState;
    private bool previousControllerReloadState;

    public int CurrentAmmo => currentAmmo;
    public bool ChamberLoaded => chamberLoaded;
    public bool IsJammed => isJammed;
    public WeaponData Data => weaponData;

    public void ConfigureWeapon(WeaponData data, Transform muzzle,
        WeaponRecoil weaponRecoil, BallisticsManager projectileManager)
    {
        weaponData = data;
        muzzlePoint = muzzle;
        recoil = weaponRecoil;
        ballistics = projectileManager;
        if (weaponData != null)
        {
            Rigidbody body = GetComponent<Rigidbody>();
            if (body != null)
                body.mass = Mathf.Max(0.1f, weaponData.weaponWeightKg);
        }
        chamberLoaded = false;
        isJammed = false;
    }

    private void Awake()
    {
        grabbable = GetComponent<Grabbable>();

        magazineSocket =
            GetComponent<MagazineSocket>();

        if (weaponData != null)
        {
            Rigidbody body = GetComponent<Rigidbody>();
            if (body != null)
                body.mass = Mathf.Max(0.1f, weaponData.weaponWeightKg);
        }

        if (recoil == null)
            recoil = GetComponent<WeaponRecoil>();

        chamberLoaded = false;
        isJammed = false;
    }

    private IEnumerator Start()
    {
        // Let the magazine and socket finish Awake/Start, then make sure a placed
        // magazine is connected before the gun is picked up for the first shot.
        yield return null;
        if (magazineSocket != null)
            magazineSocket.EnsureStartingMagazineInserted();

        if (!chamberLoaded && !isJammed && magazineSocket != null)
            chamberLoaded = magazineSocket.TryFeedRound();
        UpdateAmmo();
    }

    private void Update()
    {
        UpdateAmmo();

        if (weaponData == null || muzzlePoint == null || grabbable == null)
            return;

        Keyboard keyboard = Keyboard.current;
        SimulatedHand holder = grabbable.CurrentHolder;
        bool triggerHeld = grabbable.IsHeld &&
            ((holder != null && holder.TriggerPressed) ||
             (keyboard != null && keyboard.spaceKey.isPressed));

        if (!grabbable.IsHeld)
        {
            remainingBurstShots = 0;
            previousTriggerState = triggerHeld;
            return;
        }

        bool reloadPressed = keyboard != null && keyboard.rKey.wasPressedThisFrame;
        reloadPressed |= ControllerReloadPressedThisFrame();
        if (reloadPressed)
            Reload();

        // Temporary desktop chamber/clear input.
        if (keyboard != null && keyboard.cKey.wasPressedThisFrame)
        {
            OperateSlide();
        }

        bool triggerPressed =
            triggerHeld && !previousTriggerState;

        HandleFiring(
            triggerHeld,
            triggerPressed
        );

        previousTriggerState = triggerHeld;

        UpdateAmmo();
    }

    public void Reload()
    {
        if (magazineSocket == null || !magazineSocket.ReloadMagazine())
        {
            if (debugLogs)
                Debug.LogWarning("Reload failed: no free magazine is available.", this);
            return;
        }

        isJammed = false;
        remainingBurstShots = 0;
        if (!chamberLoaded)
            chamberLoaded = magazineSocket.TryFeedRound();
        UpdateAmmo();

        if (debugLogs)
            Debug.Log(weaponData.weaponName + " reloaded. Press trigger to fire.", this);
    }

    private bool ControllerReloadPressedThisFrame()
    {
        UnityEngine.XR.InputDevice device =
            UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand);
        bool pressed = device.isValid && device.TryGetFeatureValue(
            UnityEngine.XR.CommonUsages.primaryButton, out bool value) && value;
        bool justPressed = pressed && !previousControllerReloadState;
        previousControllerReloadState = pressed;
        return justPressed;
    }

    private void UpdateAmmo()
    {
        Magazine magazine =
            magazineSocket.CurrentMagazine;

        currentAmmo = magazine != null
            ? magazine.CurrentRounds
            : 0;
    }

    public void OperateSlide()
    {
        remainingBurstShots = 0;

        if (magazineSocket != null)
            magazineSocket.EnsureStartingMagazineInserted();

        if (isJammed)
        {
            isJammed = false;

            if (debugLogs)
                Debug.Log("Jam cleared!");
        }

        chamberLoaded = false;

        chamberLoaded = magazineSocket != null && magazineSocket.TryFeedRound();

        if (debugLogs)
        {
            Debug.Log(chamberLoaded
                ? "Chamber loaded!"
                : "Chamber empty!");
        }

        UpdateAmmo();
    }

    private void HandleFiring(
        bool triggerHeld,
        bool triggerPressed)
    {
        if (isJammed || !chamberLoaded)
        {
            remainingBurstShots = 0;

            if (triggerPressed && debugLogs)
            {
                Debug.Log(isJammed
                    ? "Weapon jammed! Press C."
                    : "Chamber empty! Press C.");
            }

            return;
        }

        double now = Time.timeAsDouble;

        switch (weaponData.fireMode)
        {
            case FireMode.SemiAutomatic:

                if (triggerPressed &&
                    now >= nextShotTime)
                {
                    Fire();

                    nextShotTime =
                        now + weaponData.FireInterval;
                }

                break;

            case FireMode.Burst:

                if (triggerPressed &&
                    remainingBurstShots == 0 &&
                    now >= nextShotTime)
                {
                    remainingBurstShots =
                        weaponData.burstCount;

                    nextShotTime = now;
                }

                while (remainingBurstShots > 0 &&
                       chamberLoaded &&
                       !isJammed &&
                       now >= nextShotTime)
                {
                    remainingBurstShots--;

                    Fire();

                    nextShotTime +=
                        weaponData.FireInterval;
                }

                break;

            case FireMode.Automatic:

                if (!triggerHeld)
                    break;

                if (triggerPressed)
                {
                    nextShotTime =
                        System.Math.Max(
                            nextShotTime, now);
                }

                while (chamberLoaded &&
                       !isJammed &&
                       now >= nextShotTime)
                {
                    Fire();

                    nextShotTime +=
                        weaponData.FireInterval;
                }

                break;
        }
    }

    private void Fire()
    {
        if (!chamberLoaded || isJammed)
            return;

        // Consume the chambered round.
        chamberLoaded = false;

        if (NetworkRangeAuthority.IsOnline && NetworkRangeAuthority.Instance != null)
        {
            NetworkRangeAuthority.Instance.RequestShot(
                muzzlePoint.position, muzzlePoint.forward, weaponData);
            // Clients render a local prediction; the host's projectile is the authority.
            if (!NetworkManager.Singleton.IsServer && ballistics != null)
                ballistics.Spawn(muzzlePoint.position, muzzlePoint.forward, weaponData);
        }
        else if (ballistics != null)
            ballistics.Spawn(muzzlePoint.position, muzzlePoint.forward, weaponData);

        if (recoil != null)
        {
            recoil.ApplyRecoil(weaponData,
                grabbable.SupportHolder != null);
        }

        // Simplified simulated malfunction.
        if (Random.value < weaponData.jamChance)
        {
            isJammed = true;
            remainingBurstShots = 0;

            if (debugLogs)
                Debug.Log("Weapon jammed!");
        }
        else
        {
            chamberLoaded =
                magazineSocket.TryFeedRound();
        }

        UpdateAmmo();

        if (debugLogs)
        {
            Debug.Log(
                weaponData.weaponName +
                " Fired! Magazine: " +
                currentAmmo +
                " | Chamber: " +
                chamberLoaded
            );
        }
    }
}
