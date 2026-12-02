// PuzzleKit — PuzzleKitImporter.cs: Editor: crunchy PS1 import settings for PuzzleKit textures/models only
//   (doesn't touch other assets).

using UnityEditor;
using UnityEngine;

namespace PuzzleKit.EditorTools
{
    /// <summary>
    /// Import settings for everything inside a PuzzleKit folder, so textures stay crunchy and
    /// icons stay sharp. Only touches PuzzleKit — your other assets are left alone.
    /// To give your own textures the same look, put them in a folder named "PS1Textures".
    /// </summary>
    public class PuzzleKitImporter : AssetPostprocessor
    {
        static bool InKit(string p) => p.Contains("/PuzzleKit/") || p.Contains("/PS1Textures/");

        void OnPreprocessTexture()
        {
            if (!InKit(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            ti.filterMode = FilterMode.Point;
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.isReadable = false;

            if (assetPath.Contains("/PuzzleKitIcons/"))
            {
                ti.textureType = TextureImporterType.Default;  // loaded as Texture2D by InteractionIconUI
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 32;
            }
            else
            {
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.maxTextureSize = 128;
            }
        }

        void OnPreprocessModel()
        {
            if (!assetPath.Contains("/PuzzleKit/")) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.importNormals = ModelImporterNormals.Calculate;
            mi.normalSmoothingAngle = 0f;   // faceted, PS1-style
            mi.addCollider = false;
            mi.importAnimation = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }
    }
}
