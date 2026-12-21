using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace aRandomKiwi.ARS
{
    public class ScreenRecorder : MonoBehaviour
    {
        public static bool wantScreenShot = false;
        public static string saveName = "";
        public static bool screenshotSaved = false;

        public int captureWidth = 1920;
        public int captureHeight = 1080;

        public GameObject hideGameObject;
        public bool optimizeForManyScreenshots = true;

        public enum Format { RAW, JPG, PNG, PPM };
        public Format format = Format.JPG;

        public string folder;

        private Rect rect;
        private RenderTexture renderTexture;
        private Texture2D screenShot;
        private int lastWidth;
        private int lastHeight;

        private string GetPath(string fn)
        {
            string ret = Utils.getBasePathRSPreviews();
            return Path.Combine(ret, fn) + ".dat";
        }

        private void EnsureBuffers(int width, int height)
        {
            if (renderTexture != null && (lastWidth != width || lastHeight != height))
            {
                Destroy(renderTexture);
                renderTexture = null;
            }

            if (screenShot != null && (lastWidth != width || lastHeight != height))
            {
                Destroy(screenShot);
                screenShot = null;
            }

            if (renderTexture == null)
            {
                rect = new Rect(0, 0, width, height);
                renderTexture = new RenderTexture(width, height, 24);
                screenShot = new Texture2D(width, height, TextureFormat.RGB24, false);
                lastWidth = width;
                lastHeight = height;
            }
        }

        private void OnDestroy()
        {
            if (renderTexture != null)
            {
                Destroy(renderTexture);
                renderTexture = null;
            }
            if (screenShot != null)
            {
                Destroy(screenShot);
                screenShot = null;
            }
        }

        private void LateUpdate()
        {
            if (!wantScreenShot)
                return;

            screenshotSaved = false;
            wantScreenShot = false;

            string currentSaveName = saveName;
            string filename = GetPath(currentSaveName);

            if (hideGameObject != null)
                hideGameObject.SetActive(false);

            try
            {
                Camera cam = GetComponent<Camera>() ?? Find.Camera;
                if (cam == null)
                {
                    Log.Warning("[RimSaves] ScreenRecorder: Camera not found for capture.");
                    return;
                }

                int width = Mathf.Max(64, captureWidth);
                int height = Mathf.Max(64, captureHeight);
                EnsureBuffers(width, height);

                RenderTexture prevTarget = cam.targetTexture;
                RenderTexture prevActive = RenderTexture.active;

                try
                {
                    cam.targetTexture = renderTexture;
                    cam.Render();

                    RenderTexture.active = renderTexture;
                    screenShot.ReadPixels(rect, 0, 0);
                    screenShot.Apply(false, false);
                }
                finally
                {
                    cam.targetTexture = prevTarget;
                    RenderTexture.active = prevActive;
                }

                byte[] fileHeader = null;
                byte[] fileData = format switch
                {
                    Format.RAW => screenShot.GetRawTextureData(),
                    Format.PNG => screenShot.EncodeToPNG(),
                    Format.JPG => screenShot.EncodeToJPG(),
                    _ => screenShot.GetRawTextureData()
                };

                if (format == Format.PPM)
                {
                    string headerStr = $"P6\n{(int)rect.width} {(int)rect.height}\n255\n";
                    fileHeader = System.Text.Encoding.ASCII.GetBytes(headerStr);
                }

                if (fileData == null || fileData.Length == 0)
                {
                    Log.Warning("[RimSaves] ScreenRecorder: Image data empty.");
                    return;
                }
                //Async disk writing via  ThreadPool (to avoid calling Thread for every save ops)
                Task.Run(() =>
                {
                    try
                    {
                        string dir = Path.GetDirectoryName(filename);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                            Directory.CreateDirectory(dir);

                        using (var fs = new FileStream(filename, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                        {
                            if (fileHeader != null)
                                fs.Write(fileHeader, 0, fileHeader.Length);
                            fs.Write(fileData, 0, fileData.Length);
                        }

                        screenshotSaved = true;

                        // Purge cache
                        LongEventHandler.ExecuteWhenFinished(() =>
                        {
                            if (filename != null && Utils.cachedPreviews != null && Utils.cachedPreviews.ContainsKey(filename))
                            {
                                Utils.cachedPreviews.Remove(filename);
                                Dialog_FileList_Patch.InvalidateDialogCaches();
                                Utils.removeCachedPreview(filename);

                            }
                        });
                    }
                    catch (Exception e)
                    {
                        Log.Error($"[RimSaves] Preview error ({filename}) : {e}");
                    }
                });
            }
            catch (Exception ex)
            {
                Log.Error($"[RimSaves] ScreenRecorder capture error : {ex}");
            }
            finally
            {
                if (hideGameObject != null)
                    hideGameObject.SetActive(true);

                if (!optimizeForManyScreenshots)
                    OnDestroy();
            }
        }
    }
}