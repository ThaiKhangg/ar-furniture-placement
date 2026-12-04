using System.IO;
using System.Threading.Tasks;
using UnityEngine;
#if GLTFAST
using GLTFast;
#endif

namespace ARFurniture.Data
{
    /// <summary>
    /// Ho tro nap dong tep .glb tu StreamingAssets bang goi Unity glTFast
    /// (bat ky hieu bien dich GLTFAST trong Player Settings khi da cai goi glTFast).
    /// </summary>
    public static class GltfRuntimeLoader
    {
        public static async Task<bool> TryLoadGlbIntoParent(string relativeGlbPath, Transform parent)
        {
#if GLTFAST
            string fullPath = Path.Combine(Application.streamingAssetsPath, "ARFurnitureData", relativeGlbPath);
            string uri = fullPath.StartsWith("http") || fullPath.StartsWith("jar:")
                ? fullPath
                : "file://" + fullPath;

            var gltf = new GltfImport();
            bool loaded = await gltf.Load(uri);
            if (!loaded) return false;
            return await gltf.InstantiateMainSceneAsync(parent);
#else
            await Task.CompletedTask;
            return false;
#endif
        }
    }
}

