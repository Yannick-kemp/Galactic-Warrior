using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Site lock of the polymart.be web demo (POLYMART_SITE build only): anywhere but polymart.be, the
/// game stops and only shows a link to the official demo.
///
/// <b>Against what.</b> Web game portals scrape Unity WebGL builds and republish them with their own
/// ads. The .htaccess of play/ already refuses to serve our files to another site (anti-hotlink); this
/// lock covers files that were copied. It reads the page address inside the game itself
/// (<see cref="Application.absoluteURL"/>): the HTML page is far too easy to edit to carry the check.
///
/// <b>Not in the YouTube Playables build</b>, which runs on YouTube's own domains.
///
/// <b>What it does not do.</b> Someone who patches the WebAssembly can remove it: it discourages
/// mass republishing, it does not stop an expert. The other chapters are not in the web build anyway
/// (YouTubeBuildSceneStripper).
///
/// localhost and 127.0.0.1 stay allowed, to test a build on one's own machine.
/// </summary>
public sealed class WebSiteLock : MonoBehaviour
{
    const string OfficialUrl = "https://polymart.be/games/galactic-warrior/play/";

    static readonly string[] AllowedHosts = { "polymart.be", "localhost", "127.0.0.1" };

#if POLYMART_SITE && UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void GW_OpenUrl(string url);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void CheckAtLaunch()
    {
        if (IsAllowed(Application.absoluteURL)) return;
        var go = new GameObject("WebSiteLock");
        DontDestroyOnLoad(go);
        go.AddComponent<WebSiteLock>();
    }
#endif

    /// <summary>True for polymart.be and its subdomains (www.), and for local addresses.</summary>
    public static bool IsAllowed(string pageUrl)
    {
        if (string.IsNullOrEmpty(pageUrl)) return false;
        if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out Uri uri)) return false;

        string host = uri.Host.ToLowerInvariant();
        foreach (string allowed in AllowedHosts)
            if (host == allowed || host.EndsWith("." + allowed, StringComparison.Ordinal)) return true;
        return false;
    }

    GUIStyle _title, _body, _button;

    void Update()
    {
        // The game restarts time and sound when it leaves pause: cut them again every frame.
        Time.timeScale = 0f;
        AudioListener.pause = true;
        if (EventSystem.current != null) EventSystem.current.enabled = false;
    }

    void OnGUI()
    {
        GUI.depth = -10000;
        if (_title == null)
        {
            _title = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 34, fontStyle = FontStyle.Bold, wordWrap = true };
            _body = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 20, wordWrap = true };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 22, fontStyle = FontStyle.Bold };
            _title.normal.textColor = _body.normal.textColor = new Color(0.95f, 0.91f, 0.86f);
        }

        var screen = new Rect(0, 0, Screen.width, Screen.height);
        GUI.color = Color.black;
        GUI.DrawTexture(screen, Texture2D.whiteTexture);
        GUI.color = Color.white;

        float w = Mathf.Min(760f, Screen.width - 40f);
        float x = (Screen.width - w) / 2f, y = Screen.height / 2f - 150f;
        GUI.Label(new Rect(x, y, w, 60f), "GALACTIC WARRIOR", _title);
        GUI.Label(new Rect(x, y + 70f, w, 90f),
            "This demo only runs on polymart.be.\nCette démo ne se joue que sur polymart.be.", _body);
        if (GUI.Button(new Rect((Screen.width - 360f) / 2f, y + 180f, 360f, 56f), "polymart.be", _button))
        {
#if POLYMART_SITE && UNITY_WEBGL && !UNITY_EDITOR
            GW_OpenUrl(OfficialUrl);
#else
            Application.OpenURL(OfficialUrl);
#endif
        }
    }
}
