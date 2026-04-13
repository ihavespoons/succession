using RimSuccession.Chat;
using UnityEngine;
using Verse;

namespace RimSuccession.UI
{
    /// <summary>
    /// Chat overlay. Non-modal, draggable, shows recent messages with a compose field.
    /// </summary>
    public class Window_Chat : Window
    {
        private string _input = "";
        private Vector2 _scroll;

        public override Vector2 InitialSize => new Vector2(420f, 360f);

        public Window_Chat()
        {
            doCloseX = true;
            draggable = true;
            resizeable = true;
            preventCameraMotion = false;
            closeOnClickedOutside = false;
            closeOnAccept = false;
            layer = WindowLayer.GameUI;
            ChatManager.Instance.MarkRead();
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Small;

            float inputHeight = 30f;
            float logHeight = inRect.height - inputHeight - 10f;

            var logRect = new Rect(0, 0, inRect.width, logHeight);
            var history = ChatManager.Instance.History;

            float lineHeight = Text.LineHeight;
            float contentHeight = history.Count * lineHeight + 10f;

            var viewRect = new Rect(0, 0, logRect.width - 20f, contentHeight);
            Widgets.BeginScrollView(logRect, ref _scroll, viewRect);

            float y = 0;
            foreach (var entry in history)
            {
                var r = new Rect(0, y, viewRect.width, lineHeight);
                if (entry.IsSystem)
                {
                    GUI.color = Color.gray;
                    Widgets.Label(r, $"— {entry.Content}");
                }
                else
                {
                    GUI.color = Color.white;
                    Widgets.Label(r, $"<b>{entry.PlayerName}:</b> {entry.Content}");
                }
                y += lineHeight;
            }
            GUI.color = Color.white;

            // Auto-scroll to bottom if at the bottom already.
            if (_scroll.y > contentHeight - logRect.height - 20f)
            {
                _scroll.y = contentHeight;
            }

            Widgets.EndScrollView();

            // Input row.
            var inputRect = new Rect(0, logHeight + 5f, inRect.width - 70f, inputHeight);
            var buttonRect = new Rect(inRect.width - 65f, logHeight + 5f, 65f, inputHeight);

            GUI.SetNextControlName("RimSuccessionChatInput");
            _input = Widgets.TextField(inputRect, _input);

            bool send = Widgets.ButtonText(buttonRect, "Send");
            // Handle Enter key when input is focused.
            if (GUI.GetNameOfFocusedControl() == "RimSuccessionChatInput"
                && Event.current.isKey
                && Event.current.keyCode == KeyCode.Return)
            {
                send = true;
                Event.current.Use();
            }

            if (send && !string.IsNullOrWhiteSpace(_input))
            {
                ChatManager.Instance.Send(_input.Trim());
                _input = "";
            }
        }
    }
}
