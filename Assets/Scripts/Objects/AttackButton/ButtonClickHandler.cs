using Assets.Scripts.Characteres.WarriorController;
using Assets.Scripts.Objects.Game;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class ButtonClickHandler : MonoBehaviour,
    IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    /// <summary>
    /// Raised whenever the physical attack button is pressed (pointer down), regardless of
    /// whether the attack actually resolves. Used by the WarriorScene tutorial to validate
    /// the "press attack" step. Not fired by internal/world-touch attack calls.
    /// </summary>
    public static event System.Action OnAttackButtonPressed;

    [Header("Button Reference")]
    [SerializeField] private Button attackButton;
    [SerializeField] private RectTransform buttonRectTransform;
    [SerializeField] private Vector2 anchoredPos = new Vector2(2f, -180.5f); // used only if followWarrior = false

    [SerializeField] private float extraDownPixels = 24f;   // try 16..40
    [SerializeField] private float extraDownWorld = 0.08f;  // try 0.05..0.20
    [SerializeField] private bool clampY = false;           // IMPORTANT: false lets it go lower

    [Header("Follow Warrior (NEW)")]
    [SerializeField] private bool followWarrior = true;
    [SerializeField] private Canvas rootCanvas;          // canvas containing this button
    [SerializeField] private Camera worldCamera;         // gameplay camera (MainCamera)
    [SerializeField] private Vector3 worldOffsetFromFeet = new Vector3(0f, -0.55f, 0f);
    [SerializeField] private bool clampInsideCanvas = true;
    [SerializeField] private Vector2 canvasPadding = new Vector2(16f, 16f);
    [SerializeField, Min(0f)] private float followLerpSpeed = 25f; // 0 = snap instantly

    [Header("Hold Attack (optional)")]
    [SerializeField] private bool repeatWhileHeld = false;
    [SerializeField] private float repeatInterval = 0.08f;

    [Header("UI Input Block (important)")]
    [SerializeField] private float uiBlockOnPress = 0.20f;
    [SerializeField] private float uiBlockPerRepeat = 0.12f;

    [Header("Refs")]
    [SerializeField] private Warrior warrior;

    // Keyboard shortcut (desktop browser with no controller, see RelicGamepadInput.KeyboardMode):
    // the mouse drives the Warrior, so the left hand attacks from the keyboard. X sits at the same
    // place on QWERTY and AZERTY, next to the relic keys (C arms the Power Combo, X then lands it),
    // and matches the X attack button of the gamepad. The key letter is drawn in the middle of
    // the button so the player sees both ways to attack.
    private const KeyCode AttackKey = KeyCode.X;
    private const string AttackKeyLabel = "X";
    private const float KeycapSize = 30f;      // button local units (the button is scaled 1.75)
    private const float KeycapFontSize = 17f;

    private GameObject _keycap;
    private bool _keyHeld;

    private Coroutine _holdRoutine;
    private bool _pressed;

    private RectTransform _canvasRect;
    private Collider2D _warriorCollider;

    [SerializeField] private RectTransform followSpace; // parent space where anchoredPosition is applied

    private void Awake()
    {
        if (attackButton == null) attackButton = GetComponent<Button>();
        if (buttonRectTransform == null) buttonRectTransform = GetComponent<RectTransform>();

        if (warrior == null)
            warrior = Warrior.Instance != null ? Warrior.Instance : FindFirstObjectByType<Warrior>();

        if (rootCanvas == null)
            rootCanvas = GetComponentInParent<Canvas>();

        if (rootCanvas != null)
            _canvasRect = rootCanvas.GetComponent<RectTransform>();

        if (worldCamera == null)
            worldCamera = Camera.main;

        if (warrior != null)
            _warriorCollider = warrior.GetComponent<Collider2D>();

        if (buttonRectTransform == null) buttonRectTransform = GetComponent<RectTransform>();
        if (rootCanvas == null) rootCanvas = GetComponentInParent<Canvas>();
        if (worldCamera == null) worldCamera = Camera.main;

        // IMPORTANT: anchoredPosition is relative to parent, so use parent rect
        if (followSpace == null && buttonRectTransform != null)
            followSpace = buttonRectTransform.parent as RectTransform;
    }

    private void Start()
    {
        if (!followWarrior && buttonRectTransform != null)
            buttonRectTransform.anchoredPosition = anchoredPos;
    }

    private void Update()
    {
        bool keyboard = RelicGamepadInput.KeyboardMode;
        ShowKeycap(keyboard);

        // Release first, so a key let go during a pause never leaves a hold-repeat running.
        if (_keyHeld && (!keyboard || !Input.GetKey(AttackKey)))
            ReleaseKey();

        if (!keyboard)
            return;

        // Never attack while paused, frozen (demo end, tutorial gate) or input-locked.
        if (PauseButtonUI.IsPaused || Time.timeScale <= 0f)
            return;
        if (InputMgr.Instance != null && InputMgr.Instance.InputLocked)
            return;

        if (!_keyHeld && Input.GetKeyDown(AttackKey))
            PressKey();
    }

    // Same flow as a pointer press on the button (tutorial event, attack, optional hold-repeat),
    // minus the world-input block: there is no click to swallow, and the mouse must stay free
    // to move the Warrior while the key attacks.
    private void PressKey()
    {
        _keyHeld = true;
        _pressed = true;

        OnAttackButtonPressed?.Invoke();
        AttackOnce();

        if (repeatWhileHeld && _holdRoutine == null)
            _holdRoutine = StartCoroutine(HoldAttackRoutine());
    }

    private void ReleaseKey()
    {
        _keyHeld = false;
        _pressed = false;

        if (_holdRoutine != null)
        {
            StopCoroutine(_holdRoutine);
            _holdRoutine = null;
        }
    }

    private void ShowKeycap(bool show)
    {
        if (_keycap == null)
        {
            if (!show || buttonRectTransform == null)
                return;
            _keycap = RelicGamepadInput.BuildCenteredKeycap(buttonRectTransform, AttackKeyLabel, KeycapSize, KeycapFontSize);
        }

        if (_keycap.activeSelf != show)
            _keycap.SetActive(show);
    }

    private void LateUpdate()
    {
        if (!followWarrior) return;
        FollowButtonUnderWarrior();
    }

    private void FollowButtonUnderWarrior()
    {
        if (warrior == null || buttonRectTransform == null || followSpace == null) return;

        // Reacquire collider if needed
        if (_warriorCollider == null)
            _warriorCollider = warrior.GetComponent<Collider2D>();

        // 1) World target near feet
        Vector3 worldTarget;
        if (_warriorCollider != null)
        {
            Bounds b = _warriorCollider.bounds;
            worldTarget = new Vector3(b.center.x, b.min.y, 0f) + worldOffsetFromFeet;
        }
        else
        {
            worldTarget = warrior.transform.position + worldOffsetFromFeet;
        }

        // Extra world down
        worldTarget += Vector3.down * extraDownWorld;

        // 2) World -> Screen (always world camera)
        Camera camWorld = worldCamera != null ? worldCamera : Camera.main;
        Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(camWorld, worldTarget);

        // Extra screen/UI down (more visible than -2 px)
        screenPoint.y -= extraDownPixels;

        // 3) Screen -> Local (Overlay => null camera)
        Camera uiCam = null;
        if (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            uiCam = rootCanvas.worldCamera != null ? rootCanvas.worldCamera : camWorld;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(followSpace, screenPoint, uiCam, out Vector2 localPoint))
            return;

        // 4) Clamp (X always optional, Y optional)
        if (clampInsideCanvas)
        {
            Rect r = followSpace.rect;
            Vector2 half = r.size * 0.5f;
            Vector2 halfBtn = buttonRectTransform.rect.size * 0.5f;

            float minX = -half.x + halfBtn.x + canvasPadding.x;
            float maxX = half.x - halfBtn.x - canvasPadding.x;
            localPoint.x = Mathf.Clamp(localPoint.x, minX, maxX);

            if (clampY)
            {
                float minY = -half.y + halfBtn.y + canvasPadding.y;
                float maxY = half.y - halfBtn.y - canvasPadding.y;
                localPoint.y = Mathf.Clamp(localPoint.y, minY, maxY);
            }
        }

        // 5) Apply
        if (followLerpSpeed <= 0f)
        {
            buttonRectTransform.anchoredPosition = localPoint;
        }
        else
        {
            float t = 1f - Mathf.Exp(-followLerpSpeed * Time.unscaledDeltaTime);
            buttonRectTransform.anchoredPosition =
                Vector2.Lerp(buttonRectTransform.anchoredPosition, localPoint, t);
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        _pressed = true;

        OnAttackButtonPressed?.Invoke();

        ConsumeUiAndBlockWorld(eventData, uiBlockOnPress);
        AttackOnce();

        if (repeatWhileHeld && _holdRoutine == null)
            _holdRoutine = StartCoroutine(HoldAttackRoutine());
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        ReleasePress(eventData);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        ReleasePress(eventData);
    }

    private void OnDisable()
    {
        if (_holdRoutine != null)
        {
            StopCoroutine(_holdRoutine);
            _holdRoutine = null;
        }
        _pressed = false;
        _keyHeld = false;
    }

    private void ReleasePress(PointerEventData eventData)
    {
        _pressed = false;

        if (_holdRoutine != null)
        {
            StopCoroutine(_holdRoutine);
            _holdRoutine = null;
        }

        ConsumeUiAndBlockWorld(eventData, uiBlockPerRepeat);
    }

    private void ConsumeUiAndBlockWorld(PointerEventData eventData, float blockDuration)
    {
        if (warrior != null)
            warrior.NotifyUIConsumedInput(blockDuration);

        eventData?.Use();
    }

    private void AttackOnce()
    {
        if (warrior == null) return;

        warrior.NotifyUIConsumedInput(uiBlockPerRepeat);
        warrior.RequestPrimaryAttackFromUIButton();
    }

    private IEnumerator HoldAttackRoutine()
    {
        while (_pressed)
        {
            yield return new WaitForSeconds(repeatInterval);
            if (!_pressed) break;
            AttackOnce();
        }

        _holdRoutine = null;
    }
}