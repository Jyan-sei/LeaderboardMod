using System;
using System.Reflection;
using HarmonyLib;
using LeaderboardMod.Logging;
using LeaderboardMod.Session;
using LeaderboardMod.Sync;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace LeaderboardMod.UI;

/// <summary>
/// Main-menu overlay cloned from KrokMP's Open Multiplayer Mod Menu button
/// (KROKMP_MENU_OPEN_BUTTON, itself cloned from RunSettings/Presets/Cancel).
/// Sized like CatPatch's square launcher (105px * menu scale).
/// </summary>
internal static class LbSettingsMenu
{
	private const string ButtonName = "LEADERBOARD_MENU_OPEN_BUTTON";
	private const string PanelName = "LEADERBOARD_SETTINGS_PANEL";
	private const string MpButtonName = "KROKMP_MENU_OPEN_BUTTON";
	private const float CatPatchButtonPx = 105f;
	private const float ButtonGapPx = 10f;
	private const float PanelPad = 56f;

	private static PreRunScript _attached;
	private static GameObject _button;
	private static GameObject _panel;
	private static Toggle _dailyToggle;
	private static bool _loggedReady;

	// TypeByName walks every loaded assembly: resolve once, retry once after 10s,
	// then stick with the fallback instead of rescanning every menu frame.
	private const float ResolveRetryAfterSeconds = 10f;
	private static bool _scaleResolved;
	private static bool _scaleRetryScheduled;
	private static float _scaleRetryAt;
	private static float _cachedScale = 1f;
	private static bool _mpMissCached;
	private static bool _mpRetryScheduled;
	private static float _mpRetryAt;

	internal static void Tick()
	{
		PreRunScript prerun = PreRunScript.instance;
		if (prerun == null)
		{
			DestroyUi();
			return;
		}

		if (_attached != prerun)
		{
			DestroyUi();
			_attached = prerun;
			_mpMissCached = false;
			_mpRetryScheduled = false;
		}

		EnsureUi(prerun);

		bool warning = prerun.contentWarning != null && prerun.contentWarning.activeInHierarchy;
		if (warning && _panel != null)
			_panel.SetActive(false);

		if (_button != null)
			_button.SetActive(!warning);

		if (_panel != null && _panel.activeSelf && Input.GetKeyDown(KeyCode.Escape))
			_panel.SetActive(false);
	}

	internal static void Shutdown()
	{
		DestroyUi();
	}

	private static void EnsureUi(PreRunScript prerun)
	{
		Transform root = prerun.transform;
		if (_button == null)
			_button = FindChild(root, ButtonName);

		GameObject mp = _mpMissCached ? null : FindChild(root, MpButtonName);
		if (mp == null && !_mpMissCached)
		{
			if (!_mpRetryScheduled)
			{
				_mpRetryScheduled = true;
				_mpRetryAt = Time.unscaledTime + ResolveRetryAfterSeconds;
			}
			else if (Time.unscaledTime >= _mpRetryAt)
			{
				_mpMissCached = true;
			}
		}
		else if (mp != null)
		{
			_mpRetryScheduled = false;
		}

		GameObject template = mp ?? FindTemplateButton(root);
		if (template == null)
			return;

		if (_button == null)
			_button = CloneLauncherButton(template, root);

		if (_button == null)
			return;

		RectTransform dest = _button.GetComponent<RectTransform>();
		RectTransform canvasRt = prerun.GetComponent<RectTransform>() ?? (RectTransform)root;
		PlaceCatPatchSized(dest, canvasRt, mp != null ? mp.GetComponent<RectTransform>() : null);

		if (_panel == null)
			BuildPanel(root, template);

		SyncToggle();

		if (!_loggedReady)
		{
			_loggedReady = true;
			LbLog.Step("DailyMap:Menu", mp != null
				? "LB Settings button placed left of Open Multiplayer Mod Menu"
				: "LB Settings button placed using Cancel template (KrokMP button not found yet)");
		}
	}

	private static GameObject FindTemplateButton(Transform root)
	{
		Transform cancel = root.Find("RunSettings/Presets/Cancel");
		return cancel != null ? cancel.gameObject : null;
	}

	private static GameObject CloneLauncherButton(GameObject template, Transform root)
	{
		GameObject button = UnityEngine.Object.Instantiate(template, root, false);
		button.name = ButtonName;
		button.SetActive(true);

		TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>(true);
		if (label != null)
		{
			label.text = "LB Settings";
			label.enableWordWrapping = true;
			label.alignment = TextAlignmentOptions.Center;
		}

		UILocalizer localizer = button.GetComponentInChildren<UILocalizer>(true);
		if (localizer != null)
			UnityEngine.Object.Destroy(localizer);

		UITooltip tooltip = button.GetComponentInChildren<UITooltip>(true);
		if (tooltip != null)
		{
			tooltip.skipLocale = true;
			tooltip.tipName = "Leaderboard Mod";
			tooltip.tipDesc = "Daily Run and other Leaderboard Mod options.";
		}

		Button uiButton = button.GetComponent<Button>();
		if (uiButton != null)
		{
			uiButton.onClick.RemoveAllListeners();
			try
			{
				uiButton.onClick.SetPersistentListenerState(0, UnityEventCallState.Off);
			}
			catch
			{
				// no persistent listener
			}
			uiButton.onClick.AddListener(TogglePanel);
		}

		return button;
	}

	private static void PlaceCatPatchSized(RectTransform dest, RectTransform canvasRt, RectTransform mp)
	{
		if (dest == null || canvasRt == null)
			return;

		dest.SetParent(canvasRt, false);
		dest.anchorMin = new Vector2(0.5f, 0.5f);
		dest.anchorMax = new Vector2(0.5f, 0.5f);
		dest.pivot = Vector2.zero;

		float sizePx = CatPatchButtonPx * GetMenuScale();
		Vector2 screenBl;
		if (mp != null)
		{
			Vector3[] corners = new Vector3[4];
			mp.GetWorldCorners(corners);
			Vector2 mpBl = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
			screenBl = new Vector2(mpBl.x - ButtonGapPx - sizePx, mpBl.y);
		}
		else
		{
			screenBl = new Vector2(Screen.width * 0.3f - ButtonGapPx - sizePx, 0f);
		}

		Vector2 screenTr = screenBl + new Vector2(sizePx, sizePx);
		if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screenBl, null, out Vector2 localBl))
			return;
		RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screenTr, null, out Vector2 localTr);

		dest.anchoredPosition = localBl;
		dest.sizeDelta = new Vector2(Mathf.Abs(localTr.x - localBl.x), Mathf.Abs(localTr.y - localBl.y));
		if (mp != null)
			dest.SetSiblingIndex(mp.GetSiblingIndex());
	}

	private static float GetMenuScale()
	{
		if (_scaleResolved)
			return _cachedScale;

		try
		{
			Type type = AccessTools.TypeByName("KrokoshaCasualtiesMP.UIMainMenu");
			MethodInfo method = type?.GetMethod("GetMenuUIScale", BindingFlags.Public | BindingFlags.Static);
			if (method != null && method.Invoke(null, null) is float scale)
			{
				_cachedScale = Mathf.Clamp(scale, 0.5f, 3f);
				_scaleResolved = true;
				return _cachedScale;
			}
		}
		catch
		{
		}

		if (!_scaleRetryScheduled)
		{
			_scaleRetryScheduled = true;
			_scaleRetryAt = Time.unscaledTime + ResolveRetryAfterSeconds;
			return _cachedScale;
		}

		if (Time.unscaledTime >= _scaleRetryAt)
			_scaleResolved = true; // stick with fallback for good

		return _cachedScale;
	}

	private static void BuildPanel(Transform root, GameObject template)
	{
		TMP_FontAsset font = null;
		float fontSize = 22f;
		TextMeshProUGUI templateLabel = template.GetComponentInChildren<TextMeshProUGUI>(true);
		if (templateLabel != null)
		{
			font = templateLabel.font;
			fontSize = templateLabel.fontSize;
		}

		Sprite bg = null;
		Image templateImage = template.GetComponent<Image>();
		if (templateImage != null)
			bg = templateImage.sprite;

		_panel = new GameObject(PanelName, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
		_panel.transform.SetParent(root, false);
		RectTransform panelRt = _panel.GetComponent<RectTransform>();
		panelRt.anchorMin = new Vector2(0.5f, 0.5f);
		panelRt.anchorMax = new Vector2(0.5f, 0.5f);
		panelRt.pivot = new Vector2(0.5f, 0.5f);
		panelRt.sizeDelta = new Vector2(960f, 560f);
		Image panelImage = _panel.GetComponent<Image>();
		panelImage.sprite = bg;
		panelImage.color = new Color(0.42f, 0.42f, 0.42f, 0.98f);
		panelImage.raycastTarget = true;
		_panel.transform.SetAsLastSibling();
		_panel.SetActive(false);

		GameObject inner = new GameObject("Inner", typeof(RectTransform), typeof(Image));
		inner.transform.SetParent(_panel.transform, false);
		RectTransform innerRt = inner.GetComponent<RectTransform>();
		innerRt.anchorMin = Vector2.zero;
		innerRt.anchorMax = Vector2.one;
		innerRt.offsetMin = new Vector2(12f, 12f);
		innerRt.offsetMax = new Vector2(-12f, -12f);
		Image innerImage = inner.GetComponent<Image>();
		innerImage.sprite = bg;
		innerImage.color = new Color(0.1f, 0.1f, 0.1f, 0.98f);
		innerImage.raycastTarget = true;

		GameObject content = new GameObject("Content", typeof(RectTransform));
		content.transform.SetParent(inner.transform, false);
		RectTransform contentRt = content.GetComponent<RectTransform>();
		contentRt.anchorMin = Vector2.zero;
		contentRt.anchorMax = Vector2.one;
		contentRt.offsetMin = new Vector2(PanelPad, PanelPad);
		contentRt.offsetMax = new Vector2(-PanelPad, -PanelPad);

		CreateText("Title", content.transform, "Leaderboard Mod", font, fontSize + 8f,
			new Vector2(0f, 0f), new Vector2(720f, 44f), FontStyles.Bold);

		Button close = CreateTextButton("Close", inner.transform, "X", font, fontSize,
			new Vector2(-14f, -14f), new Vector2(40f, 36f), new Vector2(1f, 1f), bg);
		close.onClick.AddListener(() => _panel.SetActive(false));

		GameObject row = new GameObject("DailyRunRow", typeof(RectTransform));
		row.transform.SetParent(content.transform, false);
		RectTransform rowRt = row.GetComponent<RectTransform>();
		rowRt.anchorMin = new Vector2(0f, 1f);
		rowRt.anchorMax = new Vector2(1f, 1f);
		rowRt.pivot = new Vector2(0f, 1f);
		rowRt.anchoredPosition = new Vector2(0f, -56f);
		rowRt.sizeDelta = new Vector2(0f, 40f);

		TextMeshProUGUI rowLabel = CreateText("DailyRunLabel", row.transform, "Daily Run", font, fontSize + 2f,
			new Vector2(0f, 0f), new Vector2(180f, 40f), FontStyles.Bold);
		RectTransform labelRt = rowLabel.rectTransform;
		labelRt.anchorMin = new Vector2(0f, 0f);
		labelRt.anchorMax = new Vector2(0f, 1f);
		labelRt.pivot = new Vector2(0f, 0.5f);
		labelRt.anchoredPosition = Vector2.zero;
		labelRt.sizeDelta = new Vector2(180f, 0f);
		rowLabel.alignment = TextAlignmentOptions.MidlineLeft;

		_dailyToggle = CreateCheckbox(row.transform, new Vector2(188f, 0f), bg);
		_dailyToggle.SetIsOnWithoutNotify(DailyMapSetting.Enabled);
		_dailyToggle.onValueChanged.AddListener(OnDailyToggle);

		string body =
			"While true, this will use a designated daily run seed to generate the world, retrieved from the Leaderboard Mod servers. This will opt you into the Daily Run leaderboard section of the website.\n\n" +
			"The map will be the same in every *NEW* run you begin, until the daily run ends and the next map is available. (Every 24h)";

		TextMeshProUGUI desc = CreateText("DailyRunDesc", content.transform, body, font, Math.Max(16f, fontSize - 2f),
			new Vector2(0f, -108f), new Vector2(0f, 0f), FontStyles.Normal);
		RectTransform descRt = desc.rectTransform;
		descRt.anchorMin = new Vector2(0f, 0f);
		descRt.anchorMax = new Vector2(1f, 1f);
		descRt.pivot = new Vector2(0f, 1f);
		descRt.anchoredPosition = Vector2.zero;
		descRt.sizeDelta = Vector2.zero;
		descRt.offsetMin = new Vector2(0f, 8f);
		descRt.offsetMax = new Vector2(-8f, -116f);
		desc.enableWordWrapping = true;
		desc.overflowMode = TextOverflowModes.Overflow;
		desc.extraPadding = true;
		desc.margin = new Vector4(2f, 6f, 2f, 10f);
		desc.alignment = TextAlignmentOptions.TopLeft;
		desc.color = new Color(0.82f, 0.82f, 0.82f, 1f);
	}

	private static void OnDailyToggle(bool on)
	{
		DailyMapSetting.Enabled = on;
		if (on)
			DailySeedClient.PrefetchAsync();
		LbLog.Step("DailyMap:Menu", $"Daily Run={(on ? "on" : "off")}");
	}

	private static void TogglePanel()
	{
		if (_panel == null)
			return;
		bool open = !_panel.activeSelf;
		_panel.SetActive(open);
		if (open)
		{
			_panel.transform.SetAsLastSibling();
			SyncToggle();
		}
	}

	private static void SyncToggle()
	{
		if (_dailyToggle == null)
			return;
		if (_dailyToggle.isOn != DailyMapSetting.Enabled)
			_dailyToggle.SetIsOnWithoutNotify(DailyMapSetting.Enabled);
	}

	private static Toggle CreateCheckbox(Transform parent, Vector2 anchoredPos, Sprite sprite)
	{
		GameObject box = new GameObject("DailyRunCheck", typeof(RectTransform), typeof(Image), typeof(Toggle));
		box.transform.SetParent(parent, false);
		RectTransform rt = box.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0f, 0.5f);
		rt.anchorMax = new Vector2(0f, 0.5f);
		rt.pivot = new Vector2(0f, 0.5f);
		rt.anchoredPosition = anchoredPos;
		rt.sizeDelta = new Vector2(28f, 28f);
		Image bg = box.GetComponent<Image>();
		bg.sprite = sprite;
		bg.color = new Color(0.22f, 0.22f, 0.22f, 1f);

		GameObject mark = new GameObject("Mark", typeof(RectTransform), typeof(Image));
		mark.transform.SetParent(box.transform, false);
		RectTransform markRt = mark.GetComponent<RectTransform>();
		markRt.anchorMin = Vector2.zero;
		markRt.anchorMax = Vector2.one;
		markRt.offsetMin = new Vector2(5f, 5f);
		markRt.offsetMax = new Vector2(-5f, -5f);
		Image markImage = mark.GetComponent<Image>();
		markImage.sprite = sprite;
		markImage.color = Color.white;
		markImage.raycastTarget = false;

		Toggle toggle = box.GetComponent<Toggle>();
		toggle.targetGraphic = bg;
		toggle.graphic = markImage;
		toggle.isOn = false;
		return toggle;
	}

	private static TextMeshProUGUI CreateText(
		string name, Transform parent, string text, TMP_FontAsset font, float fontSize,
		Vector2 anchoredPos, Vector2 size, FontStyles style)
	{
		GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
		go.transform.SetParent(parent, false);
		RectTransform rt = go.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0f, 1f);
		rt.anchorMax = new Vector2(0f, 1f);
		rt.pivot = new Vector2(0f, 1f);
		rt.anchoredPosition = anchoredPos;
		rt.sizeDelta = size;
		TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
		if (font != null)
			tmp.font = font;
		tmp.fontSize = fontSize;
		tmp.fontStyle = style;
		tmp.color = Color.white;
		tmp.alignment = TextAlignmentOptions.Left;
		tmp.enableWordWrapping = false;
		tmp.raycastTarget = false;
		tmp.text = text;
		return tmp;
	}

	private static Button CreateTextButton(
		string name, Transform parent, string text, TMP_FontAsset font, float fontSize,
		Vector2 anchoredPos, Vector2 size, Vector2 anchor, Sprite sprite)
	{
		GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
		go.transform.SetParent(parent, false);
		RectTransform rt = go.GetComponent<RectTransform>();
		rt.anchorMin = anchor;
		rt.anchorMax = anchor;
		rt.pivot = new Vector2(1f, 1f);
		rt.anchoredPosition = anchoredPos;
		rt.sizeDelta = size;
		Image image = go.GetComponent<Image>();
		image.sprite = sprite;
		image.color = new Color(0.25f, 0.25f, 0.25f, 1f);
		TextMeshProUGUI label = CreateText("Label", go.transform, text, font, fontSize,
			Vector2.zero, size, FontStyles.Bold);
		RectTransform labelRt = label.rectTransform;
		labelRt.anchorMin = Vector2.zero;
		labelRt.anchorMax = Vector2.one;
		labelRt.offsetMin = Vector2.zero;
		labelRt.offsetMax = Vector2.zero;
		labelRt.pivot = new Vector2(0.5f, 0.5f);
		label.alignment = TextAlignmentOptions.Center;
		Button button = go.GetComponent<Button>();
		button.targetGraphic = image;
		return button;
	}

	private static GameObject FindChild(Transform root, string name)
	{
		Transform direct = root.Find(name);
		if (direct != null)
			return direct.gameObject;

		Transform[] all = root.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < all.Length; i++)
		{
			if (all[i] != null && all[i].name == name)
				return all[i].gameObject;
		}

		return null;
	}

	private static void DestroyUi()
	{
		if (_button != null)
			UnityEngine.Object.Destroy(_button);
		if (_panel != null)
			UnityEngine.Object.Destroy(_panel);
		_button = null;
		_panel = null;
		_dailyToggle = null;
		_attached = null;
		_loggedReady = false;
	}
}
