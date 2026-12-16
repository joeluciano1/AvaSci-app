using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// Thumbnail helper for LightBuzz video recordings.
/// - TryLoadCachedThumbnail: Loads only from tiny PNG cache (~5KB). Safe to call during report loading.
/// - GenerateAndCacheThumbnail: Extracts a frame from the full video JSON. Call only once after download.
/// </summary>
public static class ThumbnailHelper
{
    [Serializable]
    private class VersionInfo
    {
        public ResolutionInfo ColorResolution;
        public object ColorFormat;
    }

    [Serializable]
    private class ResolutionInfo
    {
        public int Width;
        public int Height;
    }

    private const int MAX_WIDTH = 512;
    private const int MAX_HEIGHT = 512;

    public static string GetThumbCachePath(long videoId) =>
        Path.Combine(Application.persistentDataPath, $"{videoId}_thumb.png");

    /// <summary>
    /// Loads a thumbnail from the small cached PNG file only.
    /// Returns null if no cached thumbnail exists. Very fast — safe during report loading.
    /// </summary>
    public static Texture2D TryLoadCachedThumbnail(long videoId)
    {
        string thumbPath = GetThumbCachePath(videoId);
        if (!File.Exists(thumbPath))
            return null;

        try
        {
            byte[] pngData = File.ReadAllBytes(thumbPath);
            Texture2D tex = new Texture2D(2, 2);
            if (tex.LoadImage(pngData))
                return tex;
            UnityEngine.Object.Destroy(tex);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"ThumbnailHelper: Failed to load cached PNG for {videoId}: {e.Message}");
        }

        return null;
    }

    /// <summary>
    /// Generates a thumbnail from already-deserialized video data (List of VideoSaveBody).
    /// Saves it as a PNG cache file. Call this once after GetText downloads a video.
    /// Returns the Texture2D or null if no color frame found.
    /// </summary>
    public static Texture2D GenerateAndCacheThumbnail(long videoId, List<VideoSaveBody> videoSaveBodies)
    {
        if (videoSaveBodies == null || videoSaveBodies.Count == 0)
            return null;

        // Always delete stale cached thumbnail before regenerating
        string existingThumb = GetThumbCachePath(videoId);
        if (File.Exists(existingThumb))
            File.Delete(existingThumb);

        try
        {
            int width = 0, height = 0, channels = 3;

            // Parse Version.json for resolution
            var versionFile = videoSaveBodies.FirstOrDefault(f =>
                f.FileName.Equals("Version.json", StringComparison.OrdinalIgnoreCase));

            if (versionFile != null && !string.IsNullOrEmpty(versionFile.FileData))
            {
                try
                {
                    byte[] versionBytes = Convert.FromBase64String(versionFile.FileData);
                    string versionJson = System.Text.Encoding.UTF8.GetString(versionBytes);
                    var versionInfo = JsonConvert.DeserializeObject<VersionInfo>(versionJson);
                    if (versionInfo?.ColorResolution != null)
                    {
                        width = versionInfo.ColorResolution.Width;
                        height = versionInfo.ColorResolution.Height;
                    }
                    if (versionInfo?.ColorFormat != null)
                    {
                        string fmt = versionInfo.ColorFormat.ToString().ToUpperInvariant();
                        if (fmt.Contains("BGRA") || fmt.Contains("RGBA"))
                            channels = 4;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"ThumbnailHelper [{videoId}]: Failed to parse Version.json: {e.Message}");
                }
            }

            // Find middle .color frame for a more representative thumbnail
            var colorFrames = videoSaveBodies
                .Where(f => f.FileName.EndsWith(".color", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var colorFrame = colorFrames.Count > 0 ? colorFrames[colorFrames.Count / 2] : null;

            if (colorFrame == null || string.IsNullOrEmpty(colorFrame.FileData))
            {
                // Try .depth frame as fallback
                Debug.LogWarning($"ThumbnailHelper [{videoId}]: No .color frame found. Extensions: " +
                    string.Join(", ", videoSaveBodies.Select(f => Path.GetExtension(f.FileName)).Distinct()));
                return null;
            }

            byte[] colorData = Convert.FromBase64String(colorFrame.FileData);

            Texture2D fullTexture = null;
            bool isCompressed = IsCompressedImage(colorData);

            if (!isCompressed && width > 0 && height > 0)
            {
                // Raw data — load with correct TextureFormat based on ColorFormat from Version.json
                // LightBuzz on iOS uses BGRA; TextureFormat.BGRA32 handles byte order natively
                TextureFormat texFormat;
                if (colorData.Length == width * height * 4)
                    texFormat = TextureFormat.BGRA32;
                else if (colorData.Length == width * height * 3)
                    texFormat = TextureFormat.RGB24;
                else
                {
                    Debug.LogWarning($"ThumbnailHelper [{videoId}]: Data length {colorData.Length} doesn't match {width}x{height}");
                    return null;
                }

                fullTexture = new Texture2D(width, height, texFormat, false);
                fullTexture.LoadRawTextureData(colorData);
                fullTexture.Apply();
            }
            else if (isCompressed)
            {
                // Compressed JPEG/PNG — LoadImage decodes it, but the source was BGRA
                // so we need to swap R and B after decoding
                fullTexture = new Texture2D(2, 2);
                if (!fullTexture.LoadImage(colorData))
                {
                    UnityEngine.Object.Destroy(fullTexture);
                    Debug.LogWarning($"ThumbnailHelper [{videoId}]: Failed to decode compressed image");
                    return null;
                }
                width = fullTexture.width;
                height = fullTexture.height;

                // JPEG from LightBuzz iOS has R and G swapped — fix it
                Color32[] pixels = fullTexture.GetPixels32();
                for (int i = 0; i < pixels.Length; i++)
                {
                    byte temp = pixels[i].r;
                    pixels[i].r = pixels[i].g;
                    pixels[i].g = temp;
                }
                fullTexture.SetPixels32(pixels);
                fullTexture.Apply();
            }
            else
            {
                // Raw data but no resolution from Version.json
                if (!TryInferDimensions(colorData.Length, 4, out width, out height))
                {
                    if (!TryInferDimensions(colorData.Length, 3, out width, out height))
                    {
                        Debug.LogWarning($"ThumbnailHelper [{videoId}]: Cannot determine resolution. Data length={colorData.Length}");
                        return null;
                    }
                    fullTexture = new Texture2D(width, height, TextureFormat.RGB24, false);
                }
                else
                {
                    fullTexture = new Texture2D(width, height, TextureFormat.BGRA32, false);
                }
                fullTexture.LoadRawTextureData(colorData);
                fullTexture.Apply();
            }

            // Downscale to thumbnail
            float scale = Mathf.Min((float)MAX_WIDTH / width, (float)MAX_HEIGHT / height);
            int thumbW = Mathf.Max(1, Mathf.RoundToInt(width * scale));
            int thumbH = Mathf.Max(1, Mathf.RoundToInt(height * scale));

            RenderTexture rt = RenderTexture.GetTemporary(thumbW, thumbH, 0);
            Graphics.Blit(fullTexture, rt);

            Texture2D thumbnail = new Texture2D(thumbW, thumbH, TextureFormat.RGB24, false);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            thumbnail.ReadPixels(new Rect(0, 0, thumbW, thumbH), 0, 0);
            thumbnail.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.Destroy(fullTexture);

            // Save as PNG cache
            byte[] pngBytes = thumbnail.EncodeToPNG();
            File.WriteAllBytes(GetThumbCachePath(videoId), pngBytes);
            Debug.Log($"ThumbnailHelper [{videoId}]: Thumbnail saved ({thumbW}x{thumbH}, {pngBytes.Length} bytes)");

            return thumbnail;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"ThumbnailHelper [{videoId}]: Failed to generate thumbnail: {e.Message}");
            return null;
        }
    }

    private static void SwapRedBlueGPU(Texture2D texture)
    {
        // Use a temporary material with a simple shader to swap R and B channels
        Material swapMat = new Material(Shader.Find("Hidden/Internal-Colored"));

        // If that shader isn't available, fall back to CPU swap
        if (swapMat == null || swapMat.shader == null)
        {
            SwapRedBlueCPU(texture);
            return;
        }

        int w = texture.width;
        int h = texture.height;
        RenderTexture rt = RenderTexture.GetTemporary(w, h, 0);
        Graphics.Blit(texture, rt);

        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;

        Texture2D result = new Texture2D(w, h, TextureFormat.RGBA32, false);
        result.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        result.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);

        // Now swap on the GPU-read-back pixels (this is in linear/gamma correct space)
        Color32[] pixels = result.GetPixels32();
        for (int i = 0; i < pixels.Length; i++)
        {
            byte temp = pixels[i].r;
            pixels[i].r = pixels[i].b;
            pixels[i].b = temp;
        }

        texture.Reinitialize(w, h, TextureFormat.RGBA32, false);
        texture.SetPixels32(pixels);
        texture.Apply();

        UnityEngine.Object.Destroy(result);
        UnityEngine.Object.Destroy(swapMat);
    }

    private static void SwapRedBlueCPU(Texture2D texture)
    {
        Color32[] pixels = texture.GetPixels32();
        for (int i = 0; i < pixels.Length; i++)
        {
            byte temp = pixels[i].r;
            pixels[i].r = pixels[i].b;
            pixels[i].b = temp;
        }
        texture.SetPixels32(pixels);
        texture.Apply();
    }

    private static bool IsCompressedImage(byte[] data)
    {
        if (data == null || data.Length < 4) return false;
        // JPEG: starts with FF D8 FF
        if (data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return true;
        // PNG: starts with 89 50 4E 47
        if (data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47) return true;
        return false;
    }

    private static bool TryInferDimensions(int dataLength, int channels, out int width, out int height)
    {
        int[][] resolutions = {
            new[] { 640, 480 }, new[] { 1280, 720 }, new[] { 1920, 1080 },
            new[] { 320, 240 }, new[] { 960, 540 }, new[] { 848, 480 }, new[] { 424, 240 },
        };

        foreach (var res in resolutions)
        {
            if (res[0] * res[1] * channels == dataLength)
            { width = res[0]; height = res[1]; return true; }
        }

        int alt = channels == 3 ? 4 : 3;
        foreach (var res in resolutions)
        {
            if (res[0] * res[1] * alt == dataLength)
            { width = res[0]; height = res[1]; return true; }
        }

        width = 0; height = 0; return false;
    }
}
