using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using StaTSpace.Api;

namespace StaTSpace
{
    /// <summary>
    /// UI の表示。IFF アイコンはシミュ中の IFF にだけプールから貸し出し、LateUpdate でまとめて位置を更新する。
    /// ロック可能領域の画像は 1920×1080 の全画面画像を画面全体に引き伸ばして重ねる。
    /// </summary>
    internal sealed class StaTUILayer : MonoBehaviour
    {
        internal static StaTUILayer Instance { get; private set; }

        /// <summary>UI の表示 ON / OFF。自機コアの UI キーで切り替える。</summary>
        internal static bool ActivateUI;

        private const float ScreenMargin = 100f;   //画面外でもこの幅 [px] までは表示を続ける
        private const float MoveThreshold = 0.5f;  //これ以上動いたときだけ位置を代入する [canvas 単位]

        private static Font arial;

        private RectTransform iconRoot;
        private GameObject lockAreaObject;
        private Image lockAreaImage;
        private Color lockAreaColor;

        private readonly Stack<IconView> pool = new Stack<IconView>();
        private readonly List<IconView> active = new List<IconView>();
        private int uiVersion = -1;

        /// <summary>IFF 1つ分のアイコン（IFF アイコン、照準中アイコン、機体名、体力バー）。</summary>
        internal sealed class IconView
        {
            internal IFFEntry Entry;
            internal GameObject Root;
            internal RectTransform Rect;
            internal Image Icon;
            internal GameObject LockObject;
            internal Image LockImage;
            internal Text Name;
            internal GameObject HealthObject;
            internal RectTransform HealthRect;
            internal Image HealthBack;
            internal Image HealthFill;
            internal Text HealthText;
            internal bool ShowHealthText;
            internal int LastHealthText = int.MinValue;   //数字に今出している値（変わったときだけ文字列を作る）

            internal bool Visible;
            internal Vector2 LastPosition = new Vector2(float.MaxValue, float.MaxValue);
            internal Color LastIconColor;
            internal bool LastLockShown;
            internal bool ColorsInitialized;
        }

        private void Awake()
        {
            Instance = this;
            arial = Resources.GetBuiltinResource(typeof(Font), "Arial.ttf") as Font;

            //ロック可能領域。アンカーを四隅に合わせ、拡大率は画面サイズだけで決まる
            lockAreaObject = new GameObject("StaTLockArea", typeof(RectTransform), typeof(Image));
            lockAreaObject.transform.SetParent(Mod.StaTMod.transform, false);
            var areaRect = (RectTransform)lockAreaObject.transform;
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = Vector2.zero;
            areaRect.offsetMax = Vector2.zero;
            lockAreaImage = lockAreaObject.GetComponent<Image>();
            lockAreaImage.raycastTarget = false;
            lockAreaObject.SetActive(false);

            //動くアイコンは子 Canvas に分け、ロック可能領域を再構築に巻き込まない
            var iconCanvasObject = new GameObject("StaTIcons", typeof(RectTransform), typeof(Canvas));
            iconCanvasObject.transform.SetParent(Mod.StaTMod.transform, false);
            iconRoot = (RectTransform)iconCanvasObject.transform;
            iconRoot.anchorMin = new Vector2(0.5f, 0.5f);
            iconRoot.anchorMax = new Vector2(0.5f, 0.5f);
            iconRoot.sizeDelta = Vector2.zero;
            iconRoot.anchoredPosition = Vector2.zero;
        }

        // ---- 登録との連携 ----

        internal static void OnRegistered(IFFEntry entry)
        {
            if (Instance != null) Instance.Acquire(entry);
        }

        internal static void OnRemoved(IFFEntry entry)
        {
            if (Instance != null) Instance.Release(entry);
        }

        internal static void ReleaseAll()
        {
            if (Instance == null) return;
            for (int i = Instance.active.Count - 1; i >= 0; i--)
            {
                Instance.Release(Instance.active[i].Entry);
            }
        }

        internal static void OnLockStateChanged(IFFEntry entry)
        {
            //色は LateUpdate でまとめて合わせる。ここでは何もしない（呼び出し口だけ残す）
        }

        internal static void OnHealthChanged(int id)
        {
            IFFEntry entry;
            if (Instance != null && StaTIFFRegistry.TryGet(id, out entry) && entry.View != null)
            {
                UpdateHealth(entry.View);
            }
        }

        private void Acquire(IFFEntry entry)
        {
            if (entry.View != null) return;
            IconView view = pool.Count > 0 ? pool.Pop() : CreateView();
            view.Entry = entry;
            entry.View = view;
            active.Add(view);

            ApplyImages(view);
            view.Name.text = entry.IFF.myName;
            view.Name.color = StaTUI.TeamColor(entry.IFF.team);
            view.HealthObject.SetActive(entry.IFF.UseHealth);
            UpdateHealth(view);

            view.ColorsInitialized = false;
            view.LastPosition = new Vector2(float.MaxValue, float.MaxValue);
            SetVisible(view, false);
        }

        private void Release(IFFEntry entry)
        {
            IconView view = entry.View;
            if (view == null) return;
            entry.View = null;
            view.Entry = null;
            active.Remove(view);
            SetVisible(view, false);
            pool.Push(view);
        }

        private IconView CreateView()
        {
            var view = new IconView();

            view.Root = new GameObject("IFFIcon", typeof(RectTransform), typeof(Image));
            view.Root.transform.SetParent(iconRoot, false);
            view.Rect = (RectTransform)view.Root.transform;
            SetCentered(view.Rect, new Vector2(120f, 120f), Vector2.zero);
            view.Icon = view.Root.GetComponent<Image>();
            view.Icon.raycastTarget = false;

            view.LockObject = new GameObject("LockIcon", typeof(RectTransform), typeof(Image));
            view.LockObject.transform.SetParent(view.Rect, false);
            SetCentered((RectTransform)view.LockObject.transform, new Vector2(120f, 120f), Vector2.zero);
            view.LockImage = view.LockObject.GetComponent<Image>();
            view.LockImage.raycastTarget = false;

            var nameObject = new GameObject("Name", typeof(RectTransform), typeof(Text));
            nameObject.transform.SetParent(view.Rect, false);
            SetCentered((RectTransform)nameObject.transform, new Vector2(140f, 40f), new Vector2(108f, 26f));
            view.Name = nameObject.GetComponent<Text>();
            view.Name.font = arial;
            view.Name.fontSize = 18;
            view.Name.alignment = TextAnchor.MiddleLeft;
            view.Name.raycastTarget = false;

            view.HealthObject = new GameObject("HealthBar", typeof(RectTransform), typeof(Image));
            view.HealthObject.transform.SetParent(view.Rect, false);
            view.HealthRect = (RectTransform)view.HealthObject.transform;
            SetCentered(view.HealthRect, new Vector2(StaTUI.DefaultHealthBarWidth, StaTUI.DefaultHealthBarHeight), new Vector2(0f, StaTUI.DefaultHealthBarOffsetY));
            view.HealthBack = view.HealthObject.GetComponent<Image>();
            view.HealthBack.raycastTarget = false;

            var fillObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillObject.transform.SetParent(view.HealthObject.transform, false);
            var fillRect = (RectTransform)fillObject.transform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            view.HealthFill = fillObject.GetComponent<Image>();
            view.HealthFill.type = Image.Type.Filled;
            view.HealthFill.fillMethod = Image.FillMethod.Horizontal;
            view.HealthFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            view.HealthFill.raycastTarget = false;

            //体力の数字（体力バーの子）。左端・縦中央をバーの中心からのずれの位置に置き、はみ出しても切らない
            var textObject = new GameObject("HealthText", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(view.HealthObject.transform, false);
            var textRect = (RectTransform)textObject.transform;
            textRect.anchorMin = new Vector2(0.5f, 0.5f);
            textRect.anchorMax = new Vector2(0.5f, 0.5f);
            textRect.pivot = new Vector2(0f, 0.5f);
            textRect.sizeDelta = new Vector2(100f, 30f);
            textRect.localScale = Vector3.one;
            view.HealthText = textObject.GetComponent<Text>();
            view.HealthText.font = arial;
            view.HealthText.fontSize = StaTUI.DefaultHealthTextFontSize;
            view.HealthText.alignment = TextAnchor.MiddleLeft;
            view.HealthText.horizontalOverflow = HorizontalWrapMode.Overflow;
            view.HealthText.verticalOverflow = VerticalWrapMode.Overflow;
            view.HealthText.raycastTarget = false;
            textObject.SetActive(false);

            view.Root.SetActive(false);
            return view;
        }

        private static void SetCentered(RectTransform rect, Vector2 size, Vector2 position)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            rect.localScale = Vector3.one;
        }

        private static void ApplyImages(IconView view)
        {
            var iff = view.Entry.IFF;
            var block = view.Entry.Block;
            view.Icon.sprite = StaTUI.ResolveIFFIcon(block, iff.xmlIcon);
            view.LockImage.sprite = StaTUI.ResolveLockIcon(iff.xmlLockIcon);
            view.HealthBack.sprite = StaTUI.ResolveHealthBar(block, StaTUIImage.HealthBarBack);
            view.HealthFill.sprite = StaTUI.ResolveHealthBar(block, StaTUIImage.HealthBarFill);
            view.HealthBack.color = StaTUI.GetColor(StaTUIColor.HealthBack);
            view.Name.color = StaTUI.TeamColor(iff.team);

            //体力バーの大きさと位置
            Vector2 barSize, barOffset;
            StaTUI.ResolveHealthBarLayout(block, out barSize, out barOffset);
            view.HealthRect.sizeDelta = barSize;
            view.HealthRect.anchoredPosition = barOffset;

            //体力の数字
            view.ShowHealthText = iff.UseHealth && StaTUI.ResolveHealthTextVisible(block, iff.showHealthText);
            view.HealthText.gameObject.SetActive(view.ShowHealthText);
            if (view.ShowHealthText)
            {
                Vector2 textOffset;
                int fontSize;
                StaTUI.ResolveHealthTextLayout(block, barSize, out textOffset, out fontSize);
                ((RectTransform)view.HealthText.transform).anchoredPosition = textOffset;
                view.HealthText.fontSize = fontSize;
                Font font = StaTUI.HealthFont;
                view.HealthText.font = font != null ? font : arial;
                view.LastHealthText = int.MinValue;   //次の UpdateHealth で書き直す
            }
        }

        private static void UpdateHealth(IconView view)
        {
            var iff = view.Entry.IFF;
            if (!iff.UseHealth) return;
            float ratio = iff.HealthRatio;
            Color color = StaTUI.HealthColor(ratio);
            view.HealthFill.fillAmount = ratio;
            view.HealthFill.color = color;
            if (view.ShowHealthText)
            {
                if (view.LastHealthText != iff.health)
                {
                    view.LastHealthText = iff.health;
                    view.HealthText.text = iff.health.ToString();
                }
                view.HealthText.color = color;
            }
        }

        private static void SetVisible(IconView view, bool visible)
        {
            if (view.Visible == visible) return;
            view.Visible = visible;
            view.Root.SetActive(visible);
        }

        // ---- 毎フレーム ----

        private void LateUpdate()
        {
            bool simulating = StaTSim.IsSimulating;

            //画像・色の変更を表示中のものへ反映
            if (StaTUI.Version != uiVersion)
            {
                uiVersion = StaTUI.Version;
                lockAreaImage.sprite = StaTUI.ResolveLockArea();
                for (int i = 0; i < active.Count; i++)
                {
                    ApplyImages(active[i]);
                    UpdateHealth(active[i]);
                    active[i].ColorsInitialized = false;
                }
                lockAreaColor = new Color(-1f, -1f, -1f, -1f);
            }

            bool show = simulating && ActivateUI;

            //ロック可能領域（被ミサイル警告中は警告色）
            if (lockAreaObject.activeSelf != show) lockAreaObject.SetActive(show);
            if (show)
            {
                if (lockAreaImage.sprite == null) lockAreaImage.sprite = StaTUI.ResolveLockArea();
                Color color = StaTUI.GetColor(StaTAlert.IsActive ? StaTUIColor.Alert : StaTUIColor.LockAreaFrame);
                if (color != lockAreaColor)
                {
                    lockAreaColor = color;
                    lockAreaImage.color = color;
                }
            }

            Camera camera = Camera.main;
            if (!show || camera == null)
            {
                for (int i = 0; i < active.Count; i++) SetVisible(active[i], false);
                return;
            }

            float scale = Mod.ModCanvas.scaleFactor;
            if (scale <= 0f) scale = 1f;
            float halfWidth = Screen.width * 0.5f;
            float halfHeight = Screen.height * 0.5f;

            for (int i = 0; i < active.Count; i++)
            {
                IconView view = active[i];
                IFFEntry entry = view.Entry;
                if (entry.Block == null || !entry.IFF.alive)
                {
                    SetVisible(view, false);
                    continue;
                }

                Vector3 screen = camera.WorldToScreenPoint(entry.Transform.position);
                bool visible = screen.z > 0f
                    && screen.x > -ScreenMargin && screen.x < Screen.width + ScreenMargin
                    && screen.y > -ScreenMargin && screen.y < Screen.height + ScreenMargin;
                SetVisible(view, visible);
                if (!visible) continue;

                var position = new Vector2((screen.x - halfWidth) / scale, (screen.y - halfHeight) / scale);
                if ((position - view.LastPosition).sqrMagnitude >= MoveThreshold * MoveThreshold)
                {
                    view.LastPosition = position;
                    view.Rect.anchoredPosition = position;
                }

                ApplyState(view);
            }
        }

        /// <summary>色と照準中アイコン。変わったときだけ代入する。</summary>
        private static void ApplyState(IconView view)
        {
            IFFEntry entry = view.Entry;
            var iff = entry.IFF;

            bool friend = !iff.isEnemy && iff.team == StaTTargetController.MyTeam;
            Color color = friend ? StaTUI.GetColor(StaTUIColor.Friend) : StaTUI.LockColor(entry.LockState);
            bool lockShown = !friend && StaTTargetController.LockingSomething && StaTTargetController.CurrentAimID == entry.ID;

            if (!view.ColorsInitialized || color != view.LastIconColor)
            {
                view.LastIconColor = color;
                view.Icon.color = color;
                view.LockImage.color = color;
            }
            if (!view.ColorsInitialized || lockShown != view.LastLockShown)
            {
                view.LastLockShown = lockShown;
                view.LockObject.SetActive(lockShown);
            }
            view.ColorsInitialized = true;
        }
    }
}
