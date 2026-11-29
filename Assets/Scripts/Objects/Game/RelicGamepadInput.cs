using Assets.Scripts.Relics.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.Objects.Game
{
    /// <summary>
    /// Gamepad and keyboard shortcuts for the relic buttons.
    ///
    /// Gamepad, same layout as the DevXbox build:
    ///   D-pad ↓ Shield   ← Sprint   → Key (contextual)
    ///   LB Power Combo (arm, the next attack triggers it)   RB Ice-Ball (arm, aim with the stick, Y fires)
    ///
    /// Keyboard (desktop browser without a controller, where the mouse drives the Warrior in Tap
    /// mode: the left hand stays on the keyboard for the relics, the right hand on the mouse):
    ///   S Shield   D Sprint   E Key   C Power Combo   F Ice-Ball   (X attacks: ButtonClickHandler)
    /// These letters sit at the same place on QWERTY and AZERTY (no A/Q/Z/W/M).
    ///
    /// Health and Memory are not mapped: they trigger on their own, the player never uses them.
    /// Pressing the Power Combo / Ice-Ball shortcut again cancels the armed relic
    /// (RelicUIController handles it).
    ///
    /// Each press goes through the exact flow of a click (RelicUIController.ActivateRelicById, or the
    /// slot's own button for a standalone slot like the Key), so touch and mouse keep working
    /// in parallel. Relics are found by id at runtime: no Inspector wiring, the component installs
    /// itself. A small badge on each relic button shows the button or key that uses it: pad
    /// glyphs while a controller is connected, key letters in keyboard mode.
    ///
    /// Web build only (GamepadSupport.Enabled); inert on the Android build.
    /// </summary>
    public class RelicGamepadInput : MonoBehaviour
    {
        private enum Glyph { Up, Down, Left, Right, LB, RB }

        // What the badges currently show.
        private enum BadgeMode { None, Pad, Keys }

        private static readonly (string relicId, Glyph glyph)[] PadMapping =
        {
            ("relic_shield", Glyph.Down),
            ("relic_sprint", Glyph.Left),
            ("relic_key", Glyph.Right),
            ("relic_power_combo", Glyph.LB),
            ("relic_IceBall", Glyph.RB),
        };

        private static readonly (string relicId, KeyCode key, string label)[] KeyMapping =
        {
            ("relic_shield", KeyCode.S, "S"),
            ("relic_sprint", KeyCode.D, "D"),
            ("relic_key", KeyCode.E, "E"),
            ("relic_power_combo", KeyCode.C, "C"),
            ("relic_IceBall", KeyCode.F, "F"),
        };

        private RelicUIController _controller;
        private readonly GameObject[] _padBadges = new GameObject[PadMapping.Length];
        private readonly GameObject[] _keyBadges = new GameObject[KeyMapping.Length];
        private BadgeMode _badgeMode;
        private float _nextSearch;

        /// <summary>
        /// Keyboard mode: desktop browser with no controller connected. Phones and tablets use
        /// touch, and a connected controller takes over the relics with its own buttons.
        /// </summary>
        public static bool KeyboardMode => GamepadSupport.Enabled && !Application.isMobilePlatform && !GamepadSupport.Connected;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!GamepadSupport.Enabled)
                return;

            var go = new GameObject("RelicGamepadInput");
            DontDestroyOnLoad(go);
            go.AddComponent<RelicGamepadInput>();
        }

        private void Update()
        {
            if (_controller == null)
            {
                // Present in gameplay scenes only (and may appear after the scene loads):
                // looked for once a second rather than every frame.
                if (Time.unscaledTime < _nextSearch)
                    return;
                _nextSearch = Time.unscaledTime + 1f;

                _controller = FindFirstObjectByType<RelicUIController>();
                _badgeMode = BadgeMode.None;
                for (int i = 0; i < _padBadges.Length; i++)
                    _padBadges[i] = null;
                for (int i = 0; i < _keyBadges.Length; i++)
                    _keyBadges[i] = null;
                if (_controller == null)
                    return;
            }

            BadgeMode wanted = GamepadSupport.Connected ? BadgeMode.Pad
                             : KeyboardMode ? BadgeMode.Keys
                             : BadgeMode.None;
            if (wanted != _badgeMode)
                ShowBadges(wanted);

            // Never consume relics while paused, frozen (demo end, tutorial gate) or input-locked.
            if (PauseButtonUI.IsPaused || Time.timeScale <= 0f)
                return;
            if (InputMgr.Instance != null && InputMgr.Instance.InputLocked)
                return;

            // Edge-triggered so a held key or button fires once. Unknown ids are a safe no-op.
            if (KeyboardMode)
            {
                foreach (var (relicId, key, _) in KeyMapping)
                {
                    if (Input.GetKeyDown(key))
                        Activate(relicId);
                }
                return;
            }

#if ENABLE_INPUT_SYSTEM
            var pad = GamepadSupport.Pad;
            if (pad == null)
                return;

            if (pad.dpad.down.wasPressedThisFrame) Activate("relic_shield");
            if (pad.dpad.left.wasPressedThisFrame) Activate("relic_sprint");
            if (pad.dpad.right.wasPressedThisFrame) Activate("relic_key");
            if (pad.leftShoulder.wasPressedThisFrame) Activate("relic_power_combo");
            if (pad.rightShoulder.wasPressedThisFrame) Activate("relic_IceBall");
#endif
        }

        // Relics listed in RelicUIController go through its click flow. The others (in the demo
        // HUD: the Key) are standalone RelicUIButton slots that handle their own click,
        // so the shortcut presses their button — the exact path of a tap. A non-interactable button
        // (e.g. the Key outside a lock's window) ignores it, like a real click would.
        private void Activate(string relicId)
        {
            if (_controller.ActivateRelicById(relicId))
                return;

            Button button = FindStandaloneButton(relicId);
            if (button != null && button.isActiveAndEnabled && button.interactable)
                button.onClick.Invoke();
        }

        private Button ResolveButton(string relicId)
        {
            Button button = _controller.GetRelicButton(relicId);
            return button != null ? button : FindStandaloneButton(relicId);
        }

        private static Button FindStandaloneButton(string relicId)
        {
            foreach (RelicUIButton slot in FindObjectsByType<RelicUIButton>(FindObjectsSortMode.None))
            {
                if (slot.Definition != null && slot.Definition.relicId == relicId)
                    return slot.GetComponent<Button>();
            }
            return null;
        }

        // ── Button badges (discoverability, purely visual) ───────────────────────────

        private void ShowBadges(BadgeMode mode)
        {
            _badgeMode = mode;

            for (int i = 0; i < PadMapping.Length; i++)
            {
                bool show = mode == BadgeMode.Pad;
                if (_padBadges[i] == null && show)
                {
                    Button button = ResolveButton(PadMapping[i].relicId);
                    if (button != null)
                        _padBadges[i] = BuildPadBadge(button.transform as RectTransform, PadMapping[i].glyph);
                }

                if (_padBadges[i] != null)
                    _padBadges[i].SetActive(show);
            }

            for (int i = 0; i < KeyMapping.Length; i++)
            {
                bool show = mode == BadgeMode.Keys;
                if (_keyBadges[i] == null && show)
                {
                    Button button = ResolveButton(KeyMapping[i].relicId);
                    if (button != null)
                        _keyBadges[i] = BuildKeyBadge(button.transform as RectTransform, KeyMapping[i].label);
                }

                if (_keyBadges[i] != null)
                    _keyBadges[i].SetActive(show);
            }
        }

        // Empty badge in the top-right corner of the relic button.
        private static RectTransform BuildBadgeBase(RectTransform parent, string name, Sprite sprite, Color color)
        {
            var badge = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = badge.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f); // top-right corner of the relic button
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(-6f, -6f);
            rt.sizeDelta = new Vector2(34f, 34f);

            var bg = badge.GetComponent<Image>();
            bg.sprite = sprite;
            bg.color = color;
            bg.raycastTarget = false; // never steals taps/clicks from the relic button
            return rt;
        }

        private static void AddLabel(RectTransform parent, string text, float fontSize = 15f)
        {
            var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var lrt = label.GetComponent<RectTransform>();
            lrt.SetParent(parent, false);
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = lrt.offsetMax = Vector2.zero;

            var tmp = label.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
        }

        // A keyboard key: square keycap, white border around a dark face, the letter in white.
        private static GameObject BuildKeyBadge(RectTransform parent, string letter)
        {
            RectTransform rt = BuildBadgeBase(parent, "KeyGlyph", RuntimeSprites.Solid(), Color.white);
            FillKeycap(rt, letter, 15f);
            return rt.gameObject;
        }

        /// <summary>
        /// The same keycap as the relic badges, centred on <paramref name="parent"/> (used by the
        /// attack button). Purely visual: it never takes a click.
        /// </summary>
        public static GameObject BuildCenteredKeycap(RectTransform parent, string letter, float size, float fontSize)
        {
            var badge = new GameObject("KeyGlyph", typeof(RectTransform), typeof(Image));
            var rt = badge.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(size, size);

            var bg = badge.GetComponent<Image>();
            bg.sprite = RuntimeSprites.Solid();
            bg.color = Color.white;
            bg.raycastTarget = false;

            FillKeycap(rt, letter, fontSize);
            return badge;
        }

        // Dark face inside the white border, and the letter on top.
        private static void FillKeycap(RectTransform rt, string letter, float fontSize)
        {
            var face = new GameObject("Face", typeof(RectTransform), typeof(Image));
            var frt = face.GetComponent<RectTransform>();
            frt.SetParent(rt, false);
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = new Vector2(2f, 2f);
            frt.offsetMax = new Vector2(-2f, -2f);
            var faceImg = face.GetComponent<Image>();
            faceImg.sprite = RuntimeSprites.Solid();
            faceImg.color = new Color(0.08f, 0.08f, 0.08f, 1f);
            faceImg.raycastTarget = false;

            AddLabel(rt, letter, fontSize);
        }

        private static GameObject BuildPadBadge(RectTransform parent, Glyph glyph)
        {
            RectTransform rt = BuildBadgeBase(parent, "PadGlyph", RuntimeSprites.Circle(), new Color(0f, 0f, 0f, 0.8f));

            if (glyph == Glyph.LB || glyph == Glyph.RB)
            {
                AddLabel(rt, glyph == Glyph.LB ? "LB" : "RB");
            }
            else
            {
                // A small D-pad cross (the game font has no arrow characters): grey cross with
                // the arm to press drawn in white.
                const float length = 24f;
                const float thickness = 8f;
                var grey = new Color(0.55f, 0.55f, 0.55f, 1f);

                AddBar(rt, "CrossH", new Vector2(length, thickness), Vector2.zero, grey);
                AddBar(rt, "CrossV", new Vector2(thickness, length), Vector2.zero, grey);

                float arm = (length - thickness) * 0.5f;              // length of one arm
                float offset = thickness * 0.5f + arm * 0.5f;         // arm centre from the middle
                Vector2 dir = glyph == Glyph.Up ? Vector2.up
                            : glyph == Glyph.Down ? Vector2.down
                            : glyph == Glyph.Left ? Vector2.left
                            : Vector2.right;
                Vector2 size = dir.x != 0f ? new Vector2(arm, thickness) : new Vector2(thickness, arm);
                AddBar(rt, "Pressed", size, dir * offset, Color.white);
            }

            return rt.gameObject;
        }

        private static void AddBar(RectTransform parent, string name, Vector2 size, Vector2 position, Color color)
        {
            var bar = new GameObject(name, typeof(RectTransform), typeof(Image));
            var brt = bar.GetComponent<RectTransform>();
            brt.SetParent(parent, false);
            brt.sizeDelta = size;
            brt.anchoredPosition = position;

            var img = bar.GetComponent<Image>();
            img.sprite = RuntimeSprites.Solid();
            img.color = color;
            img.raycastTarget = false;
        }
    }
}
