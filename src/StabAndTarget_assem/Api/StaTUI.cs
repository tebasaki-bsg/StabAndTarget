using System;
using System.Collections.Generic;
using Modding;
using Modding.Blocks;
using UnityEngine;

namespace StaTSpace.Api
{
    /// <summary>UI の画像の種類。</summary>
    public enum StaTUIImage
    {
        /// <summary>IFF アイコン（IFF ブロックの種類ごと）。</summary>
        IFFIcon,
        /// <summary>照準中アイコン（全体で1つ）。</summary>
        LockIcon,
        /// <summary>ロック可能領域の画像（1920×1080 の全画面画像、全体で1つ）。</summary>
        LockAreaFrame,
        /// <summary>体力バーの背景（IFF ブロックの種類ごと）。</summary>
        HealthBarBack,
        /// <summary>体力バーの中身（IFF ブロックの種類ごと）。</summary>
        HealthBarFill
    }

    /// <summary>UI の色の種類。</summary>
    public enum StaTUIColor
    {
        /// <summary>機体名の文字（チームなし）。</summary>
        TeamNone,
        TeamRed,
        TeamGreen,
        TeamOrange,
        TeamBlue,
        /// <summary>ロックしていない IFF のアイコン。</summary>
        LockNone,
        /// <summary>一次ロック中の IFF のアイコン。</summary>
        LockPrimary,
        /// <summary>二次ロック済みの IFF のアイコン。</summary>
        LockSecondary,
        /// <summary>味方の IFF のアイコン。</summary>
        Friend,
        /// <summary>ロック可能領域の画像の通常色。</summary>
        LockAreaFrame,
        /// <summary>被ミサイル警告中のロック可能領域の色。</summary>
        Alert,
        /// <summary>体力バーの中身（50% 超）。</summary>
        HealthHigh,
        /// <summary>体力バーの中身（25% 超 50% 以下）。</summary>
        HealthMid,
        /// <summary>体力バーの中身（25% 以下）。</summary>
        HealthLow,
        /// <summary>体力バーの背景。</summary>
        HealthBack
    }

    /// <summary>
    /// UI の画像と色。変更は表示中のアイコンにもすぐ反映し、その端末だけで効く（通信しない）。
    /// 同じものを複数の Mod が変えたら、最後に呼んだものが使われる。
    /// </summary>
    public static class StaTUI
    {
        private struct TypeKey : IEquatable<TypeKey>
        {
            internal Guid ModId;
            internal int LocalId;
            internal StaTUIImage Kind;

            public bool Equals(TypeKey other)
            {
                return ModId == other.ModId && LocalId == other.LocalId && Kind == other.Kind;
            }

            public override bool Equals(object obj)
            {
                return obj is TypeKey && Equals((TypeKey)obj);
            }

            public override int GetHashCode()
            {
                return ModId.GetHashCode() ^ (LocalId * 397) ^ ((int)Kind << 24);
            }
        }

        private static readonly Dictionary<StaTUIColor, Color> colors = new Dictionary<StaTUIColor, Color>();
        private static readonly Dictionary<StaTUIImage, Texture2D> globalImages = new Dictionary<StaTUIImage, Texture2D>();
        private static readonly Dictionary<TypeKey, Texture2D> typeImages = new Dictionary<TypeKey, Texture2D>();
        private static readonly Dictionary<Texture2D, Sprite> sprites = new Dictionary<Texture2D, Sprite>();
        private static Texture2D whiteTexture;

        //体力バーの位置・大きさと数字（種類ごとの指定は (modId, localId) で持ち、IFF の登録時に照合する）
        internal const float DefaultHealthBarWidth = 120f;
        internal const float DefaultHealthBarHeight = 10f;
        internal const float DefaultHealthBarOffsetY = -72f;
        internal const int DefaultHealthTextFontSize = 14;
        internal const float HealthTextAutoGap = 4f;   //数字の位置を指定しないとき、バーの右端から空ける幅

        private struct BlockTypeKey : IEquatable<BlockTypeKey>
        {
            internal Guid ModId;
            internal int LocalId;

            public bool Equals(BlockTypeKey other)
            {
                return ModId == other.ModId && LocalId == other.LocalId;
            }

            public override bool Equals(object obj)
            {
                return obj is BlockTypeKey && Equals((BlockTypeKey)obj);
            }

            public override int GetHashCode()
            {
                return ModId.GetHashCode() ^ (LocalId * 397);
            }
        }

        private struct BarLayout { internal Vector2 Size; internal Vector2 Offset; }
        private struct TextLayout { internal bool AutoOffset; internal Vector2 Offset; internal int FontSize; }

        private static BarLayout globalBarLayout = DefaultBarLayout();
        private static TextLayout globalTextLayout = DefaultTextLayout();
        private static readonly Dictionary<BlockTypeKey, BarLayout> typeBarLayouts = new Dictionary<BlockTypeKey, BarLayout>();
        private static readonly Dictionary<BlockTypeKey, TextLayout> typeTextLayouts = new Dictionary<BlockTypeKey, TextLayout>();
        private static readonly Dictionary<BlockTypeKey, bool> typeTextVisible = new Dictionary<BlockTypeKey, bool>();
        private static Font healthFont;

        /// <summary>変更のたびに増える番号。UI 側はこれが変わったら作り直す。</summary>
        internal static int Version { get; private set; }

        static StaTUI()
        {
            SetDefaultColors();
        }

        /// <summary>
        /// 全体で1つの画像（LockIcon・LockAreaFrame）を変える。成功で true。
        /// 照準中アイコンは IFF ブロックの XML の LockIcon が優先される。
        /// </summary>
        public static bool SetImage(StaTUIImage kind, Texture2D texture)
        {
            if (kind != StaTUIImage.LockIcon && kind != StaTUIImage.LockAreaFrame)
            {
                Mod.Error("StaTUI.SetImage(kind, texture) accepts only LockIcon and LockAreaFrame. Use SetImage(modId, localId, kind, texture) for " + kind + ".");
                return false;
            }
            if (texture == null)
            {
                globalImages.Remove(kind);
            }
            else
            {
                globalImages[kind] = texture;
            }
            Version++;
            return true;
        }

        /// <summary>
        /// IFF ブロックの種類ごとの画像（IFFIcon・HealthBarBack・HealthBarFill）を変える。成功で true。
        /// 種類は modId（Mod.xml の ID）と localId（ブロックの XML の &lt;ID&gt;）で指定する。texture が null なら指定を外す。
        /// </summary>
        public static bool SetImage(Guid modId, int localId, StaTUIImage kind, Texture2D texture)
        {
            if (kind != StaTUIImage.IFFIcon && kind != StaTUIImage.HealthBarBack && kind != StaTUIImage.HealthBarFill)
            {
                Mod.Error("StaTUI.SetImage(modId, localId, kind, texture) accepts only IFFIcon, HealthBarBack and HealthBarFill. Use SetImage(kind, texture) for " + kind + ".");
                return false;
            }
            var key = new TypeKey { ModId = modId, LocalId = localId, Kind = kind };
            if (texture == null)
            {
                typeImages.Remove(key);
            }
            else
            {
                typeImages[key] = texture;
            }
            Version++;
            return true;
        }

        /// <summary>色を変える。</summary>
        public static void SetColor(StaTUIColor kind, Color color)
        {
            colors[kind] = color;
            Version++;
        }

        /// <summary>今の色を返す。</summary>
        public static Color GetColor(StaTUIColor kind)
        {
            Color color;
            return colors.TryGetValue(kind, out color) ? color : Color.white;
        }

        // ---- 体力バーの位置・大きさと数字 ----

        /// <summary>
        /// 体力バーの大きさと位置の既定（全体）を変える。size は幅と高さ、offset は IFF アイコンの中心からのずれ（どちらも 1920×1080 基準の px）。
        /// 既定は size (120, 10)、offset (0, -72)。大きさが 0 以下なら false。
        /// </summary>
        public static bool SetHealthBarLayout(Vector2 size, Vector2 offset)
        {
            if (!CheckBarSize(size)) return false;
            globalBarLayout = new BarLayout { Size = size, Offset = offset };
            Version++;
            return true;
        }

        /// <summary>IFF ブロックの種類ごとに、体力バーの大きさと位置を変える。全体の既定より優先する。大きさが 0 以下なら false。</summary>
        public static bool SetHealthBarLayout(Guid modId, int localId, Vector2 size, Vector2 offset)
        {
            if (!CheckBarSize(size)) return false;
            typeBarLayouts[new BlockTypeKey { ModId = modId, LocalId = localId }] = new BarLayout { Size = size, Offset = offset };
            Version++;
            return true;
        }

        /// <summary>種類ごとの体力バーの大きさと位置の指定を外す（全体の既定に戻る）。</summary>
        public static void ClearHealthBarLayout(Guid modId, int localId)
        {
            if (typeBarLayouts.Remove(new BlockTypeKey { ModId = modId, LocalId = localId })) Version++;
        }

        /// <summary>
        /// 体力の数字の位置と文字の大きさの既定（全体）を変える。offset は体力バーの中心からのずれで、数字の左端（縦は中央）を置く点。
        /// 指定しないときの位置はバーの右隣（バーの右端から 4 px）、文字の大きさは 14。文字の大きさが 1 未満なら false。
        /// </summary>
        public static bool SetHealthTextLayout(Vector2 offset, int fontSize)
        {
            if (!CheckFontSize(fontSize)) return false;
            globalTextLayout = new TextLayout { AutoOffset = false, Offset = offset, FontSize = fontSize };
            Version++;
            return true;
        }

        /// <summary>IFF ブロックの種類ごとに、体力の数字の位置と文字の大きさを変える。全体の既定より優先する。文字の大きさが 1 未満なら false。</summary>
        public static bool SetHealthTextLayout(Guid modId, int localId, Vector2 offset, int fontSize)
        {
            if (!CheckFontSize(fontSize)) return false;
            typeTextLayouts[new BlockTypeKey { ModId = modId, LocalId = localId }] = new TextLayout { AutoOffset = false, Offset = offset, FontSize = fontSize };
            Version++;
            return true;
        }

        /// <summary>種類ごとの体力の数字の位置と文字の大きさの指定を外す（全体の既定に戻る）。</summary>
        public static void ClearHealthTextLayout(Guid modId, int localId)
        {
            if (typeTextLayouts.Remove(new BlockTypeKey { ModId = modId, LocalId = localId })) Version++;
        }

        /// <summary>
        /// IFF ブロックの種類ごとに、体力の数字を出すかを決める。IFF の XML の ShowHealthText より優先する。
        /// 数字は体力の値（SetHealth で渡した int）をそのまま出す。UseHealth が OFF の IFF には出さない。
        /// </summary>
        public static void SetHealthTextVisible(Guid modId, int localId, bool visible)
        {
            typeTextVisible[new BlockTypeKey { ModId = modId, LocalId = localId }] = visible;
            Version++;
        }

        /// <summary>種類ごとの数字を出すかの指定を外す（XML の ShowHealthText、無ければ出さない、に戻る）。</summary>
        public static void ClearHealthTextVisible(Guid modId, int localId)
        {
            if (typeTextVisible.Remove(new BlockTypeKey { ModId = modId, LocalId = localId })) Version++;
        }

        /// <summary>体力の数字のフォント（全体で1つ）。利用側 Mod が自分の AssetBundle から読んだ Font を渡す。null なら Arial に戻る。</summary>
        public static void SetHealthFont(Font font)
        {
            healthFont = font;
            Version++;
        }

        /// <summary>画像と色・体力バーの位置と大きさ・数字の設定・フォントをすべて既定に戻す。</summary>
        public static void ResetToDefault()
        {
            globalImages.Clear();
            typeImages.Clear();
            SetDefaultColors();
            globalBarLayout = DefaultBarLayout();
            globalTextLayout = DefaultTextLayout();
            typeBarLayouts.Clear();
            typeTextLayouts.Clear();
            typeTextVisible.Clear();
            healthFont = null;
            Version++;
        }

        // ---- 内部 ----

        private static void SetDefaultColors()
        {
            colors[StaTUIColor.TeamNone] = new Color(0.8f, 0.8f, 0.8f);
            colors[StaTUIColor.TeamRed] = Color.red;
            colors[StaTUIColor.TeamGreen] = new Color(0.2f, 0.8f, 0.2f);
            colors[StaTUIColor.TeamOrange] = new Color(1.0f, 0.6f, 0.1f);
            colors[StaTUIColor.TeamBlue] = new Color(0.2f, 0.6f, 1.0f);
            colors[StaTUIColor.LockNone] = new Color(0.8f, 0.8f, 0.8f);
            colors[StaTUIColor.LockPrimary] = new Color(0.2f, 0.8f, 0.2f);
            colors[StaTUIColor.LockSecondary] = Color.red;
            colors[StaTUIColor.Friend] = new Color(0.2f, 0.6f, 1.0f);
            colors[StaTUIColor.LockAreaFrame] = new Color(0.8f, 0.8f, 0.8f);
            colors[StaTUIColor.Alert] = Color.red;
            colors[StaTUIColor.HealthHigh] = new Color(0.2f, 0.8f, 0.2f);
            colors[StaTUIColor.HealthMid] = new Color(1.0f, 0.8f, 0.1f);
            colors[StaTUIColor.HealthLow] = Color.red;
            colors[StaTUIColor.HealthBack] = new Color(0f, 0f, 0f, 0.5f);
        }

        internal static Color TeamColor(MPTeam team)
        {
            switch (team)
            {
                case MPTeam.Red: return GetColor(StaTUIColor.TeamRed);
                case MPTeam.Green: return GetColor(StaTUIColor.TeamGreen);
                case MPTeam.Orange: return GetColor(StaTUIColor.TeamOrange);
                case MPTeam.Blue: return GetColor(StaTUIColor.TeamBlue);
                default: return GetColor(StaTUIColor.TeamNone);
            }
        }

        internal static Color LockColor(StaTLockState state)
        {
            switch (state)
            {
                case StaTLockState.Primary: return GetColor(StaTUIColor.LockPrimary);
                case StaTLockState.Secondary: return GetColor(StaTUIColor.LockSecondary);
                default: return GetColor(StaTUIColor.LockNone);
            }
        }

        /// <summary>体力バーの大きさと位置: 種類指定 → 全体の既定。</summary>
        internal static void ResolveHealthBarLayout(BlockBehaviour block, out Vector2 size, out Vector2 offset)
        {
            BarLayout layout = globalBarLayout;
            BarLayout typed;
            if (TryFindType(typeBarLayouts, block, out typed)) layout = typed;
            size = layout.Size;
            offset = layout.Offset;
        }

        /// <summary>体力の数字を出すか: 種類指定 → XML の ShowHealthText → 出さない。</summary>
        internal static bool ResolveHealthTextVisible(BlockBehaviour block, bool xmlShowHealthText)
        {
            bool visible;
            if (TryFindType(typeTextVisible, block, out visible)) return visible;
            return xmlShowHealthText;
        }

        /// <summary>体力の数字の位置と文字の大きさ: 種類指定 → 全体の既定。位置を指定していなければバーの右隣。</summary>
        internal static void ResolveHealthTextLayout(BlockBehaviour block, Vector2 barSize, out Vector2 offset, out int fontSize)
        {
            TextLayout layout = globalTextLayout;
            TextLayout typed;
            if (TryFindType(typeTextLayouts, block, out typed)) layout = typed;
            offset = layout.AutoOffset ? new Vector2(barSize.x * 0.5f + HealthTextAutoGap, 0f) : layout.Offset;
            fontSize = layout.FontSize;
        }

        /// <summary>体力の数字のフォント（指定が無ければ null。UI 側が Arial を使う）。</summary>
        internal static Font HealthFont { get { return healthFont; } }

        internal static Color HealthColor(float ratio)
        {
            if (ratio > 0.5f) return GetColor(StaTUIColor.HealthHigh);
            if (ratio > 0.25f) return GetColor(StaTUIColor.HealthMid);
            return GetColor(StaTUIColor.HealthLow);
        }

        /// <summary>IFF アイコン: 種類指定 → XML → 既定。</summary>
        internal static Sprite ResolveIFFIcon(BlockBehaviour block, Texture2D xmlIcon)
        {
            Texture2D texture = FindTypeImage(block, StaTUIImage.IFFIcon) ?? xmlIcon ?? DefaultTexture("IFFIcon");
            return SpriteOf(texture);
        }

        /// <summary>照準中アイコン: XML → 全体 → 既定。</summary>
        internal static Sprite ResolveLockIcon(Texture2D xmlLockIcon)
        {
            Texture2D texture = xmlLockIcon ?? Global(StaTUIImage.LockIcon) ?? DefaultTexture("LockIcon");
            return SpriteOf(texture);
        }

        /// <summary>体力バー: 種類指定 → 既定（白）。</summary>
        internal static Sprite ResolveHealthBar(BlockBehaviour block, StaTUIImage kind)
        {
            Texture2D texture = FindTypeImage(block, kind) ?? WhiteTexture();
            return SpriteOf(texture);
        }

        /// <summary>ロック可能領域: 全体 → 既定。</summary>
        internal static Sprite ResolveLockArea()
        {
            Texture2D texture = Global(StaTUIImage.LockAreaFrame) ?? DefaultTexture("LockAreaIcon");
            return SpriteOf(texture);
        }

        private static Texture2D Global(StaTUIImage kind)
        {
            Texture2D texture;
            return globalImages.TryGetValue(kind, out texture) ? texture : null;
        }

        /// <summary>ブロックの種類（modId, localId）に一致する指定を探す。指定は受け取った時点では保存だけしておき、ここで照合する。</summary>
        private static Texture2D FindTypeImage(BlockBehaviour block, StaTUIImage kind)
        {
            if (block == null || typeImages.Count == 0) return null;
            int blockId = block.BlockID;
            foreach (var pair in typeImages)
            {
                if (pair.Key.Kind != kind) continue;
                if (IsBlockType(pair.Key.ModId, pair.Key.LocalId, blockId)) return pair.Value;
            }
            return null;
        }

        /// <summary>種類ごとの指定（位置・大きさ・数字）からブロックに一致するものを探す。</summary>
        private static bool TryFindType<T>(Dictionary<BlockTypeKey, T> table, BlockBehaviour block, out T value)
        {
            value = default(T);
            if (block == null || table.Count == 0) return false;
            int blockId = block.BlockID;
            foreach (var pair in table)
            {
                if (IsBlockType(pair.Key.ModId, pair.Key.LocalId, blockId))
                {
                    value = pair.Value;
                    return true;
                }
            }
            return false;
        }

        /// <summary>(modId, localId) の種類がこのブロック ID か。Mod が読み込まれていない・元データがまだ無いときは false。</summary>
        private static bool IsBlockType(Guid modId, int localId, int blockId)
        {
            BlockPrefabInfo prefab = null;
            try
            {
                prefab = BlockPrefabInfo.FromIdModded(modId, localId);
            }
            catch (Exception)
            {
                //Mod が読み込まれていない・元データがまだ無い
            }
            return prefab != null && prefab.Type == blockId;
        }

        private static BarLayout DefaultBarLayout()
        {
            return new BarLayout { Size = new Vector2(DefaultHealthBarWidth, DefaultHealthBarHeight), Offset = new Vector2(0f, DefaultHealthBarOffsetY) };
        }

        private static TextLayout DefaultTextLayout()
        {
            return new TextLayout { AutoOffset = true, Offset = Vector2.zero, FontSize = DefaultHealthTextFontSize };
        }

        private static bool CheckBarSize(Vector2 size)
        {
            if (size.x > 0f && size.y > 0f) return true;
            Mod.Error("StaTUI.SetHealthBarLayout: size must be greater than 0.");
            return false;
        }

        private static bool CheckFontSize(int fontSize)
        {
            if (fontSize >= 1) return true;
            Mod.Error("StaTUI.SetHealthTextLayout: fontSize must be 1 or more.");
            return false;
        }

        private static Texture2D DefaultTexture(string resourceName)
        {
            try
            {
                ModTexture resource = ModResource.GetTexture(resourceName);
                return resource != null ? resource.Texture : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Texture2D WhiteTexture()
        {
            if (whiteTexture == null)
            {
                whiteTexture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var pixels = new Color[16];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
                whiteTexture.SetPixels(pixels);
                whiteTexture.Apply();
            }
            return whiteTexture;
        }

        /// <summary>テクスチャごとに Sprite を1回だけ作って共有する。</summary>
        private static Sprite SpriteOf(Texture2D texture)
        {
            if (texture == null) return null;
            Sprite sprite;
            if (sprites.TryGetValue(texture, out sprite) && sprite != null) return sprite;
            texture.wrapMode = TextureWrapMode.Clamp;
            sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            sprites[texture] = sprite;
            return sprite;
        }
    }
}
