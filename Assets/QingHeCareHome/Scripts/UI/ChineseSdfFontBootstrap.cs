using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Bootstraps crisp Chinese Dynamic Multi-Atlas SDF typography for UI Toolkit
    /// using the bundled SourceHanSansSC-Regular.otf font in Unity 2022.3.
    /// </summary>
    public sealed class ChineseSdfFontBootstrap
    {
        private const string BundledFontResourcePath = "Fonts/SourceHanSansSC-Regular";
        private const int SdfSamplingPointSize = 38;
        private const int SdfAtlasPadding = 4;
        private const int SdfAtlasResolution = 4096;

        private static FontAsset s_cachedSdfFont;
        private static Font s_cachedSourceFont;

        public FontAsset ActiveSdfFont => s_cachedSdfFont;
        public Font ActiveSourceFont => s_cachedSourceFont;

        /// <summary>
        /// Ensures PanelSettings scales fluidly across all aspect ratios with zero letterboxing.
        /// </summary>
        public static void ConfigureResponsivePanelSettings(PanelSettings panelSettings)
        {
            if (panelSettings == null)
            {
                return;
            }

            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1600, 900);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 0.5f;
            panelSettings.fallbackDpi = 96f;
            panelSettings.referenceDpi = 96f;
        }

        /// <summary>
        /// Applies Dynamic SDF SourceHanSansSC to the given UI Toolkit root element.
        /// Falls back gracefully to FontDefinition.FromFont if SDF creation fails.
        /// </summary>
        public bool ApplyToRoot(VisualElement root, Font explicitOverrideFont = null)
        {
            if (root == null)
            {
                return false;
            }

            Font sourceFont = ResolveSourceFont(explicitOverrideFont);
            if (sourceFont == null)
            {
                Debug.LogWarning("[QingHeUI] SourceHanSansSC-Regular font not found in Resources/Fonts.");
                return false;
            }

            FontAsset sdfFont = GetOrCreateSdfFont(sourceFont);
            if (sdfFont != null)
            {
                root.style.unityFontDefinition = new StyleFontDefinition(sdfFont);
                return true;
            }

            root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(sourceFont));
            return true;
        }

        /// <summary>
        /// Creates or reuses a cached Dynamic Multi-Atlas SDF FontAsset from the source OTF/TTF.
        /// </summary>
        public static FontAsset GetOrCreateSdfFont(Font sourceFont)
        {
            if (sourceFont == null)
            {
                return null;
            }

            if (s_cachedSdfFont != null && s_cachedSourceFont == sourceFont)
            {
                return s_cachedSdfFont;
            }

            try
            {
                int atlasRes = SystemInfo.maxTextureSize >= SdfAtlasResolution ? SdfAtlasResolution : 2048;
                FontAsset asset = FontAsset.CreateFontAsset(
                    sourceFont,
                    SdfSamplingPointSize,
                    SdfAtlasPadding,
                    GlyphRenderMode.SDFAA,
                    atlasRes,
                    atlasRes,
                    AtlasPopulationMode.Dynamic,
                    true);

                if (asset == null)
                {
                    asset = FontAsset.CreateFontAsset(sourceFont);
                }

                if (asset != null)
                {
                    asset.name = "SourceHanSansSC_DynamicSDF";
                    asset.isMultiAtlasTexturesEnabled = true;
                    s_cachedSourceFont = sourceFont;
                    s_cachedSdfFont = asset;
                }

                return asset;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[QingHeUI] SDF FontAsset creation fallback triggered: {ex.Message}");
                return null;
            }
        }

        private static Font ResolveSourceFont(Font explicitOverrideFont)
        {
            if (explicitOverrideFont != null)
            {
                return explicitOverrideFont;
            }

            if (s_cachedSourceFont != null)
            {
                return s_cachedSourceFont;
            }

            Font loaded = Resources.Load<Font>(BundledFontResourcePath);
            if (loaded != null)
            {
                s_cachedSourceFont = loaded;
            }

            return loaded;
        }
    }
}
