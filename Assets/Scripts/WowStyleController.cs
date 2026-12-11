using UnityEngine;
using UnityEngine.InputSystem;

// WoW-style controls:
//   W/S          forward / back (back is slower)
//   A/D          turn  (strafe while holding right mouse)
//   Q/E          strafe
//   Right drag   turn camera and character together
//   Left drag    orbit the camera only
//   Both buttons run forward
//   Left click   target a monster
//   Right click  target a monster and start auto-attacking it
//   Esc          clear target
//   1            Frostbolt (see PlayerAbilities)
//   Space        jump      Scroll  zoom      Num Lock / R  autorun
[RequireComponent(typeof(CharacterController))]
public class WowStyleController : MonoBehaviour
{
    public Transform cam;
    public float runSpeed = 7f, backSpeed = 4.5f, turnSpeed = 180f, jumpHeight = 1.6f, gravity = -20f;
    public float mouseSensitivity = 0.15f, minZoom = 2f, maxZoom = 25f;
    public Animator animator; // optional

    CharacterController cc;
    Transform anim; // visual body, bobbed while moving
    float yaw, pitch = 15f, zoom = 9f, vy, bob;
    bool autorun;
    Transform shoulder; float swing = -1f; // -1 = idle, else 0..1 progress
    public float swingTime = 0.45f;
    public float maxHealth = 100f, swordDamage = 20f, swordReach = 2.6f;
    public float Health { get; private set; }
    public bool Dead => Health <= 0;
    [Header("Slipping (heavy rain and snow)")]
    public float slipChancePerSecond = 0.25f, slipCooldown = 6f, slipDuration = 0.8f;
    float slipTimer, sinceSlip = 99f; Vector3 slipVel; Weather weatherRef;
    public bool Slipping => slipTimer > 0;
    bool swingHit; Vector3 spawnPoint; float regenDelay, hurtFlash;

    // --- Targeting & auto-attack ---
    [Tooltip("Seconds between auto-attack swings (weapon speed).")]
    public float weaponSpeed = 2.0f;
    public Monster Target { get; private set; }
    public bool AutoAttacking { get; private set; }
    public bool IsMoving { get; private set; } // moving or airborne; interrupts casts
    PlayerStats statsRef;
    /// <summary>Seconds between swings after haste.</summary>
    public float SwingTime { get { if (!statsRef) statsRef = GetComponent<PlayerStats>(); return weaponSpeed * (statsRef ? statsRef.HasteScale : 1f); } }
    float swingTimer;                 // counts down to the next swing
    Vector2 clickStart, rClickStart; float clickDrag, rClickDrag; Transform marker;
    [Tooltip("Pixels the mouse must move while a button is held before it rotates the camera. Below this it counts as a click.")]
    public float dragThreshold = 6f;
    string combatMsg; float combatMsgTime;

    public void SetTarget(Monster m, bool attack = false)
    {
        if (m != Target) AutoAttacking = false; // switching targets drops auto-attack
        Target = m;
        if (m && attack && !AutoAttacking)
        {
            AutoAttacking = true;
            swingTimer = Mathf.Max(swingTimer, 0.2f); // brief windup when starting
        }
        if (!m) AutoAttacking = false;
    }

    bool InMeleeRange(Monster m, out bool facing)
    {
        Vector3 d = m.transform.position - transform.position; d.y = 0;
        facing = Vector3.Angle(transform.forward, d) < 75f;
        return d.magnitude <= swordReach + m.radius;
    }

    void UpdateAutoAttack()
    {
        if (Target && Target.Dead) { Target = null; AutoAttacking = false; }
        swingTimer = Mathf.Max(0, swingTimer - Time.deltaTime);
        if (!Target || !AutoAttacking || swingTimer > 0 || swing >= 0) return;
        if (!InMeleeRange(Target, out bool facing)) { Msg("Out of range"); return; }
        if (!facing) { Msg("You are facing the wrong way!"); return; }
        swing = 0; swingHit = false;      // play the swing; damage lands mid-swing
        swingTimer = SwingTime;
    }

    /// <summary>Plays the sword animation without the auto-attack damage (used by melee abilities).</summary>
    public void SwingVisual() { if (swing < 0) { swing = 0; swingHit = true; } }

    // In heavy rain or snow a moving player can lose their footing: they skid and fall for a moment,
    // then pick themselves up (and get a brief opening to retaliate).
    Vector3 ApplySlip(Vector3 vel, Vector3 move)
    {
        sinceSlip += Time.deltaTime;
        if (slipTimer > 0)
        {
            slipTimer -= Time.deltaTime;
            float p = Mathf.Clamp01(1f - slipTimer / slipDuration);
            if (anim) anim.localRotation = Quaternion.Euler(-75f * Mathf.Sin(p * Mathf.PI), 0, 0);
            if (slipTimer <= 0)
            {
                slipTimer = 0;
                if (anim) anim.localRotation = Quaternion.identity;
                var ab = GetComponent<PlayerAbilities>(); if (ab) ab.TriggerProc();
            }
            return slipVel * Mathf.Lerp(1f, 0.2f, p);
        }
        if (!weatherRef) weatherRef = FindAnyObjectByType<Weather>();
        if (weatherRef && weatherRef.Slippery && cc.isGrounded && move.sqrMagnitude > 0.01f
            && sinceSlip > slipCooldown && Random.value < slipChancePerSecond * Time.deltaTime)
            StartSlip(vel);
        return vel;
    }

    public void StartSlip(Vector3 vel)
    {
        slipTimer = slipDuration; sinceSlip = 0; slipVel = new Vector3(vel.x, 0, vel.z);
        CombatText.Incoming(transform, Vector3.up * 2.7f, "You slip!", new Color(0.7f, 0.85f, 1f), 1.0f);
    }

    void Msg(string m) { combatMsg = m; combatMsgTime = 0.5f; }

    void UpdateMarker()
    {
        if (!marker)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(g.GetComponent<Collider>());
            g.name = "TargetMarker";
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color(1f, 0.15f, 0.1f) };
            g.GetComponent<Renderer>().sharedMaterial = mat;
            marker = g.transform;
        }
        marker.gameObject.SetActive(Target);
        if (!Target) return;
        float r = Target.radius * 2.6f;
        marker.position = Target.transform.position + Vector3.up * 0.05f;
        marker.localScale = new Vector3(r, 0.02f, r);
    }

    void TryClickTarget(Vector2 screenPos, bool attack = false)
    {
        if (!cam) return;
        var ray = cam.GetComponent<Camera>().ScreenPointToRay(screenPos);
        foreach (var h in Physics.RaycastAll(ray, 200f, ~0, QueryTriggerInteraction.Collide))
        {
            var m = h.collider.GetComponentInParent<Monster>();
            if (m && !m.Dead) { SetTarget(m, attack); return; }
        }
        // Clicking empty ground keeps the current target, like WoW.
    }

    public void TakeDamage(float amount, bool crit = false)
    {
        if (Dead) return;
        Health = Mathf.Max(0, Health - amount);
        regenDelay = 5f; hurtFlash = 0.3f;
        // Damage taken scrolls up over the character in red, like WoW.
        CombatText.Incoming(transform, Vector3.up * 2.3f, "-" + Mathf.RoundToInt(amount), new Color(1f, 0.15f, 0.1f), 1.1f, crit);
        if (Dead) Invoke(nameof(Revive), 3f);
    }

    void Revive()
    {
        cc.enabled = false; transform.position = spawnPoint; cc.enabled = true;
        Health = maxHealth; if (anim) anim.localRotation = Quaternion.identity;
        var stats = GetComponent<PlayerStats>(); if (stats) stats.RestoreMana();
    }

    void SwordHit()
    {
        // Auto-attack damages the current target if it's still in reach.
        if (Target && AutoAttacking && !Target.Dead && InMeleeRange(Target, out _))
        {
            PlayerStats.Attack(Target, swordDamage, DamageSchool.Physical, false);
        }
    }

    void OnGUI()
    {
        Ui.Begin();
        GUI.depth = 10; // draw before PlayerStats so the mana bar lands on top of this panel
        // Player frame: health here, mana drawn into the same panel by PlayerStats.
        Ui.Panel(new Rect(16, 16, 272, 80));
        Ui.Label(new Rect(30, 20, 200, 18), "Adventurer", 12, Ui.Dim, true);
        var hp = new Rect(28, 40, 248, 22);
        Ui.Bar(hp, "hp", Dead ? 0 : Health / maxHealth, hurtFlash > 0 ? Ui.Bad : Ui.Health,
               Dead ? "Defeated - reviving..." : "Health", Dead ? null : $"{Mathf.CeilToInt(Health)} / {maxHealth:0}");

        if (Target)
        {
            var panel = new Rect(300, 16, 272, 66);
            Ui.Panel(panel);
            Ui.Label(new Rect(314, 20, 180, 18), Target.name, 13, new Color(1f, 0.62f, 0.55f), true);
            Ui.Bar(new Rect(312, 42, 248, 22), "tgt", Mathf.Clamp01(Target.Health / Target.maxHealth), new Color(0.88f, 0.28f, 0.25f),
                   null, $"{Mathf.CeilToInt(Target.Health)} / {Target.maxHealth:0}");

            if (!AutoAttacking)
            {
                Ui.Label(new Rect(panel.x + 6, panel.yMax + 6, 300, 18), "Right-click the target to attack", 11, Ui.Dim);
            }
            else
            {
                // Swing timer, centered low on screen: fills until the next swing.
                var s = new Rect(Ui.W / 2f - 110, Ui.H - 104, 220, 8);
                float fill = 1f - swingTimer / SwingTime;
                Ui.Bar(s, "swing", fill, Ui.Gold);
                Ui.Label(new Rect(s.x, s.y - 18, s.width, 16), $"Auto-attack  {swingTimer:0.0}s", 11, Ui.Dim, false, TextAnchor.MiddleCenter);
            }
        }
        if (combatMsgTime > 0)
        {
            float a = Mathf.Clamp01(combatMsgTime * 2);
            var m = new Rect(Ui.W / 2f - 150, Ui.H / 2f - 150, 300, 30);
            Ui.Rounded(m, new Color(0.35f, 0.05f, 0.05f, 0.75f * a), 15);
            Ui.Label(m, combatMsg, 13, new Color(1f, 0.8f, 0.78f, a), true, TextAnchor.MiddleCenter);
        }
    }

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        anim = transform.Find("Body");
        shoulder = transform.Find("Body/Shoulder_R");
        yaw = transform.eulerAngles.y;
        if (!cam && Camera.main) cam = Camera.main.transform;
        Health = maxHealth; spawnPoint = transform.position;
    }

    void Update()
    {
        var kb = Keyboard.current; var mouse = Mouse.current;
        if (kb == null || mouse == null) return;
        hurtFlash -= Time.deltaTime;
        if (Dead) { Target = null; if (marker) marker.gameObject.SetActive(false); if (anim) anim.localRotation = Quaternion.Euler(-90, 0, 0); return; }
        regenDelay -= Time.deltaTime;
        if (regenDelay <= 0) Health = Mathf.Min(maxHealth, Health + 10f * Time.deltaTime); // out-of-combat regen

        bool lmb = mouse.leftButton.isPressed, rmb = mouse.rightButton.isPressed;
        combatMsgTime -= Time.deltaTime;
        // A left click (press + release with little drag) targets; a drag orbits the camera.
        if (mouse.leftButton.wasPressedThisFrame) { clickStart = mouse.position.ReadValue(); clickDrag = 0; }
        if (lmb) clickDrag += mouse.delta.ReadValue().magnitude;
        if (mouse.leftButton.wasReleasedThisFrame && clickDrag < dragThreshold) TryClickTarget(clickStart);
        // A right click (not a drag) targets and starts auto-attack; a right drag turns the character.
        if (mouse.rightButton.wasPressedThisFrame) { rClickStart = mouse.position.ReadValue(); rClickDrag = 0; }
        if (rmb) rClickDrag += mouse.delta.ReadValue().magnitude;
        if (mouse.rightButton.wasReleasedThisFrame && rClickDrag < dragThreshold) TryClickTarget(rClickStart, true);
        if (kb.escapeKey.wasPressedThisFrame) SetTarget(null);
        // A held button only becomes a camera drag once it has moved past the threshold.
        bool lDrag = lmb && clickDrag >= dragThreshold, rDrag = rmb && rClickDrag >= dragThreshold;
        bool startedDrag = (lDrag && clickDrag - mouse.delta.ReadValue().magnitude < dragThreshold)
                        || (rDrag && rClickDrag - mouse.delta.ReadValue().magnitude < dragThreshold);
        Cursor.lockState = (lDrag || rDrag) ? CursorLockMode.Locked : CursorLockMode.None;

        // --- Camera input ---
        Vector2 md = mouse.delta.ReadValue() * mouseSensitivity;
        if ((lDrag || rDrag) && !startedDrag) // skip the frame we cross the threshold so the camera doesn't jump
        {
            yaw += md.x;
            pitch = Mathf.Clamp(pitch - md.y, -35f, 80f);
        }
        zoom = Mathf.Clamp(zoom - mouse.scroll.ReadValue().y * 0.01f, minZoom, maxZoom);

        // --- Movement input ---
        float fwd = (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0);
        float strafe = (kb.eKey.isPressed ? 1 : 0) - (kb.qKey.isPressed ? 1 : 0);
        float turn = (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0);
        if (kb.numLockKey.wasPressedThisFrame || kb.rKey.wasPressedThisFrame) autorun = !autorun;
        if (fwd != 0 || (lmb && rmb)) { if (fwd < 0) autorun = false; }
        if (lmb && rmb) fwd = 1;
        if (autorun && fwd == 0) fwd = 1;

        if (rmb) { strafe += turn; turn = 0; }   // A/D strafe under right mouse
        float heading = transform.eulerAngles.y + turn * turnSpeed * Time.deltaTime;
        if (rDrag) heading = yaw;                  // character faces camera while right-dragging
        else if (!lDrag && (turn != 0 || fwd != 0 || strafe != 0))
            yaw = Mathf.LerpAngle(yaw, heading, 6f * Time.deltaTime); // camera swings in behind
        transform.rotation = Quaternion.Euler(0, heading, 0);

        Vector3 move = new Vector3(strafe, 0, fwd);
        if (move.sqrMagnitude > 1) move.Normalize();
        if (!statsRef) statsRef = GetComponent<PlayerStats>();
        float speed = (fwd < 0 ? backSpeed : runSpeed) * (statsRef ? 1f + statsRef.MoveSpeedBonus : 1f);
        Vector3 vel = transform.TransformDirection(move) * speed;
        vel = ApplySlip(vel, move);

        if (cc.isGrounded)
        {
            vy = -2f;
            if (kb.spaceKey.wasPressedThisFrame) vy = Mathf.Sqrt(2f * jumpHeight * -gravity);
        }
        vy += gravity * Time.deltaTime;
        vel.y = vy;
        cc.Move(vel * Time.deltaTime);

        // Simple run bob on the body while moving on the ground.
        bool moving = move.sqrMagnitude > 0.01f && cc.isGrounded;
        IsMoving = move.sqrMagnitude > 0.01f || !cc.isGrounded;
        if (anim)
        {
            bob = moving ? bob + Time.deltaTime * 12f : 0;
            anim.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(bob)) * 0.12f, 0);
        }
        // Sword swing: wind up overhead, then chop down and across.
        UpdateAutoAttack();
        UpdateMarker();
        if (shoulder)
        {
            Quaternion rest = Quaternion.Euler(-20f, 0, 0);
            if (swing >= 0)
            {
                swing += Time.deltaTime / swingTime;
                float t = Mathf.Clamp01(swing);
                Quaternion up = Quaternion.Euler(-170f, 0, 25f), down = Quaternion.Euler(-40f, 0, -40f);
                shoulder.localRotation = t < 0.35f
                    ? Quaternion.Slerp(rest, up, t / 0.35f)
                    : t < 0.7f ? Quaternion.Slerp(up, down, (t - 0.35f) / 0.35f)
                    : Quaternion.Slerp(down, rest, (t - 0.7f) / 0.3f);
                if (!swingHit && t >= 0.5f) { swingHit = true; SwordHit(); }
                if (swing >= 1) swing = -1;
            }
            else shoulder.localRotation = rest;
        }
        if (animator) { animator.SetFloat("Speed", moving ? speed : 0); animator.SetBool("Grounded", cc.isGrounded); }
    }

    void LateUpdate()
    {
        if (!cam) return;
        Vector3 pivot = transform.position + Vector3.up * 1.6f;
        Quaternion rot = Quaternion.Euler(pitch, yaw, 0);
        Vector3 dir = rot * Vector3.back;
        float dist = zoom;
        // Pull the camera in when terrain or objects block it.
        if (Physics.SphereCast(pivot, 0.3f, dir, out var hit, zoom, ~0, QueryTriggerInteraction.Ignore)
            && hit.transform != transform)
            dist = Mathf.Max(hit.distance - 0.1f, 0.5f);
        cam.position = pivot + dir * dist;
        cam.rotation = Quaternion.LookRotation(pivot - cam.position);
    }
}
