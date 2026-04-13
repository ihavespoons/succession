using UnityEngine;
using Verse;

namespace RimSuccession.UI
{
    /// <summary>
    /// Modal progress dialog shown during save upload or download.
    /// </summary>
    public class Window_SaveTransfer : Window
    {
        private readonly string _title;
        private long _bytesTransferred;
        private long _totalBytes = -1;
        private bool _complete;
        private string _error;

        public override Vector2 InitialSize => new Vector2(420f, 180f);

        public Window_SaveTransfer(string title)
        {
            _title = title;
            doCloseX = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public void SetTotal(long total) => _totalBytes = total;

        public void ReportProgress(long bytes) => _bytesTransferred = bytes;

        public void MarkComplete()
        {
            _complete = true;
            doCloseX = true;
        }

        public void SetError(string message)
        {
            _error = message;
            doCloseX = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            var listing = new Listing_Standard();
            listing.Begin(inRect);

            Text.Font = GameFont.Medium;
            listing.Label(_title);
            Text.Font = GameFont.Small;

            listing.Gap();

            if (!string.IsNullOrEmpty(_error))
            {
                GUI.color = Color.red;
                listing.Label("Error: " + _error);
                GUI.color = Color.white;
                if (listing.ButtonText("Close")) Close();
            }
            else if (_complete)
            {
                GUI.color = Color.green;
                listing.Label("Complete.");
                GUI.color = Color.white;
                if (listing.ButtonText("OK")) Close();
            }
            else
            {
                string bytes = _totalBytes > 0
                    ? $"{_bytesTransferred / 1024}KB / {_totalBytes / 1024}KB"
                    : $"{_bytesTransferred / 1024}KB";
                listing.Label($"Transferring... {bytes}");

                if (_totalBytes > 0)
                {
                    var barRect = listing.GetRect(24f);
                    float progress = (float)_bytesTransferred / _totalBytes;
                    Widgets.FillableBar(barRect, Mathf.Clamp01(progress));
                }
            }

            listing.End();
        }
    }
}
