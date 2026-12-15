using System.IO;
using UnityEditor;
using UnityEngine;
using Tetrinia.View;

namespace Tetrinia.EditorTools
{
    /// <summary>
    /// Assets/Resources/Art 아래의 PNG를 가져올 때 도트 그림 설정을 자동으로 건다:
    /// Pixels Per Unit 16, Filter Mode Point, Compression None, Sprite 한 장, 피벗은 목록(ArtSpecs)대로.
    /// 배경 그림(bg_sky, bg_clouds, bg_hills, bg_mid, bg_near)만 Bilinear에 최대 크기 4096.
    /// </summary>
    public class ArtImportSettings : AssetPostprocessor
    {
        public const string ArtFolder = "Assets/Resources/Art/";

        void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.StartsWith(ArtFolder) || !path.ToLowerInvariant().EndsWith(".png")) return;

            var importer = (TextureImporter)assetImporter;
            string id = Path.GetFileNameWithoutExtension(path);
            var spec = ArtSpecs.Find(id);
            bool bottom = spec != null ? spec.PivotBottom : !(id.StartsWith("tile_") || id.StartsWith("sky_"));

            var st = new TextureImporterSettings();
            importer.ReadTextureSettings(st);
            st.textureType = TextureImporterType.Sprite;
            st.spriteMode = (int)SpriteImportMode.Single;
            st.spritePixelsPerUnit = ArtLibrary.PixelsPerUnit;
            st.spriteAlignment = (int)(bottom ? SpriteAlignment.BottomCenter : SpriteAlignment.Center);
            st.spriteMeshType = SpriteMeshType.FullRect;     // 타일 반복(Tiled) 그리기에 필요
            st.spriteExtrude = 0;
            // 배경 그림(하늘·구름·언덕·들판·땅)은 도트가 아니라 큰 그림이라 부드럽게 줄여 그린다
            bool backdrop = id == "bg_sky" || id == "bg_clouds" || id == "bg_hills" || id == "bg_mid" || id == "bg_near";
            st.filterMode = backdrop ? FilterMode.Bilinear : FilterMode.Point;
            st.mipmapEnabled = false;
            st.alphaIsTransparency = true;
            st.wrapMode = TextureWrapMode.Clamp;
            st.npotScale = TextureImporterNPOTScale.None;
            importer.SetTextureSettings(st);
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            if (backdrop) importer.maxTextureSize = 4096;    // 가로 2172px이라 기본 한도(2048)에서는 줄어든다
        }
    }
}
