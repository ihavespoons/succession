using RimSuccession.Core;
using UnityEngine;
using Verse;

namespace RimSuccession.Screenshots
{
    /// <summary>
    /// Captures the current game camera view to a PNG byte array, without UI overlays.
    /// Must be called from the Unity main thread (uses Unity rendering APIs).
    /// </summary>
    public static class ScreenshotCapture
    {
        public static byte[] CaptureCurrentView(int resolution)
        {
            var cam = Find.Camera;
            if (cam == null) return null;

            int height = resolution;
            int width = Mathf.RoundToInt(resolution * ((float)Screen.width / Screen.height));

            var rt = RenderTexture.GetTemporary(width, height, 24);
            var prevRT = cam.targetTexture;
            var prevActive = RenderTexture.active;

            cam.targetTexture = rt;
            RenderTexture.active = rt;

            try
            {
                cam.Render();

                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();

                byte[] png = tex.EncodeToPNG();
                Object.Destroy(tex);
                return png;
            }
            catch (System.Exception ex)
            {
                Log.Warning($"[{Constants.ModName}] Screenshot capture failed: {ex.Message}");
                return null;
            }
            finally
            {
                cam.targetTexture = prevRT;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
