using System.IO;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

/// <summary>
/// Day 25 batch steps: the tree rebuild with its pictures, and a check that this machine's editor can write a VP8 WebM
/// video (UnityEditor.Media.MediaEncoder) - the title screen's moving background is recorded from the game's own world.
///   Unity -batchmode -quit -projectPath . -executeMethod Day25Checks.Run
/// </summary>
public static class Day25Checks
{
    public static void Run()
    {
        EncodeTest();
        TreeFix.RunAndCheck();
    }

    public static void EncodeTest()
    {
        try
        {
            var vattr = new VideoTrackAttributes { frameRate = new MediaRational(30), width = 320, height = 180, includeAlpha = false, bitRateMode = VideoBitrateMode.High };
            string path = Path.GetFullPath("Logs/encode_test.webm");
            if (File.Exists(path)) File.Delete(path);
            var tex = new Texture2D(320, 180, TextureFormat.RGBA32, false);
            using (var enc = new MediaEncoder(path, vattr))
            {
                for (int f = 0; f < 30; f++)
                {
                    var px = tex.GetPixels32();
                    for (int i = 0; i < px.Length; i++) px[i] = new Color32((byte)(f * 8), (byte)(i % 320), 120, 255);
                    tex.SetPixels32(px); tex.Apply();
                    enc.AddFrame(tex);
                }
            }
            Object.DestroyImmediate(tex);
            Debug.Log($"ENCODETEST: {(File.Exists(path) ? new FileInfo(path).Length : -1)} bytes written to {path}");
        }
        catch (System.Exception e) { Debug.Log("ENCODETEST: failed: " + e); }
    }
}
