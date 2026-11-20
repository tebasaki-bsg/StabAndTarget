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

        /// <summary>画像と色をすべて既定に戻す。</summary>
        public static void ResetToDefault()
        {
            globalImages.Clear();
            typeImages.Clear();
            SetDefaultColors();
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
                BlockPrefabInfo prefab = null;
                try
                {
                    prefab = BlockPrefabInfo.FromIdModded(pair.Key.ModId, pair.Key.LocalId);
                }
                catch (Exception)
                {
                    //Mod が読み込まれていない・元データがまだ無い
                }
                if (prefab != null && prefab.Type == blockId) return pair.Value;
            }
            return null;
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
