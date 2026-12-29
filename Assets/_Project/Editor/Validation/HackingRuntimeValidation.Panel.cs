using System;
using System.Threading.Tasks;
using QFramework;
using TMPro;
using Unomata.Core;
using Unomata.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Shape = Unomata.Gameplay.HackingPanelGraphic.Shape;

namespace Unomata.EditorValidation
{
    public static partial class HackingRuntimeValidation
    {
        // Supply draws to real Core sessions. The editor driver never writes card, time or reward projections.
        private sealed class PanelDraws : System.Random
        {
            private readonly int[] _first;
            private readonly int _wild, _dead;
            private int _roll, _draw;
            internal PanelDraws(int[] first, int wild = -1, int dead = -1)
            { _first = first; _wild = wild; _dead = dead; }

            public override double NextDouble()
            {
                _draw = 0;
                int roll = _roll++;
                if (roll / 2 == _dead && roll % 2 == 0) return .99;
                if (roll / 2 == _wild && roll % 2 == 1) return .01;
                return .5;
            }

            public override int Next(int minValue, int maxValue)
            {
                int round = _roll / 2 - 1;
                if (maxValue <= 5) return maxValue - 1; // Leave shuffle order unchanged.
                int draw = _draw++;
                int index = draw == 0 && round < _first.Length ? _first[round] : (draw * 7 + 1) % maxValue;
                if (index < minValue || index >= maxValue) throw new InvalidOperationException("Unexpected Core draw range.");
                return index;
            }
        }

        private static void CheckRound(Shape symbol, Shape direction, string digit = "")
        {
            var panel = _host.Panel;
            var current = panel.CurrentCard;
            Check(panel.IsVisible && _hack.PresentedRound == _hack.RoundRevision && _hack.PresentedSession == _hack.SessionId &&
                Card(current.DisplayedCard) == Card(_hack.CurrentCard) && current.DisplayedSymbol == symbol &&
                current.DisplayedDirection == direction && current.DisplayedGlyph == digit && current.DisplayedKey == "" &&
                (_hack.Direction == ChainDirection.Ascending) == (direction == Shape.Up), "committed card, symbol and direction " + _hack.ChainCount);
            float previous = float.NegativeInfinity;
            for (int i = 0; i < 5; i++)
            {
                var slot = panel.Option(i);
                Check(slot.gameObject.activeSelf == (i < _hack.Options.Count), "slot visibility " + i);
                if (!slot.gameObject.activeSelf) continue;
                var rect = (RectTransform)slot.transform;
                float left = rect.anchoredPosition.x + rect.rect.xMin;
                Check(left > previous && Card(slot.DisplayedCard) == Card(_hack.Options[i]) &&
                    slot.DisplayedKey == (i + 1).ToString() && slot.DisplayedDirection == Shape.None, "unchanged position and key " + i);
                previous = left + rect.rect.width;
            }
            var arrow = Field<HackingPanelGraphic>(current, "_direction");
            var mesh = arrow.canvasRenderer.GetMesh();
            Check(arrow.color == Color.white && mesh != null && mesh.vertexCount == 7 &&
                Math.Sign(mesh.vertices[1].y) == (direction == Shape.Up ? 1 : -1), "solid vertical arrow tip follows projection");
            if (digit.Length > 0)
            {
                var label = Field<TMP_Text>(current, "_glyph");
                // TMP textBounds includes the full line ascent and descent. Compare actual rendered geometry.
                float digitHeight = label.mesh.bounds.size.y;
                Cases.Add(new { name = "visible heights", digit, digitHeight, arrowHeight = mesh.bounds.size.y });
                Check(digitHeight > 0 && mesh.bounds.size.y >= .75f * digitHeight,
                    "arrow at least 75 percent of visible number height");
            }
            else Check(Field<HackingPanelGraphic>(current, "_symbol").canvasRenderer.GetMesh().vertexCount > 0,
                "special card has its own geometry");
        }

        private static async Task PanelIntegration()
        {
            _stage = "direction and duration";
            var panel = _host.Panel;
            var progress = Field<Image>(panel, "_progress").rectTransform;
            var action = Field<TMP_Text>(panel, "_action");
            await Configure(3, total: 35, draws: new PanelDraws(new[] { 29, 1 }));
            await Open();
            CheckRound(Shape.Empty, Shape.Up);
            Check(_hack.TotalTime == 35 && _hack.FGuardRemaining > 0 && action.text.EndsWith("s"), "F guard displays a wait");
            await GameSeconds(.3f); await Tap(Key.Digit1);
            CheckRound(Shape.None, Shape.Up, "5");
            Check(action.text == "END", "F unlocks without another round");
            CaptureCamera("ascending");
            await Tap(Key.F);
            Check(!_hack.IsActive && Field<GameObject>(panel, "_result").activeInHierarchy &&
                Field<TMP_Text>(panel, "_resultNumbers").text.Contains("H "), "settlement shows H");
            await Open();
            Check(!Field<GameObject>(panel, "_result").activeInHierarchy && _hack.ChainCount == 0, "new F supersedes old result immediately");

            await Configure(5, total: 45, draws: new PanelDraws(new[] { 9, 10, 0, 10, 10 }, wild: 5));
            await Open(); await Tap(Key.Digit1);
            CheckRound(Shape.None, Shape.Up, "9");
            await Tap(Key.Digit1);
            CheckRound(Shape.Reverse, Shape.Down);
            CaptureCamera("reverse");
            _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, true, Time.frameCount));
            await Frames(3);
            float frozen = progress.anchorMax.x;
            await Frames(6);
            Check(progress.anchorMax.x == frozen && _pause.IsPaused, "pause freezes time fill");
            _app.SendCommand(new SetPauseReasonCommand(_runtime.Context, PauseReason.Manual, false, Time.frameCount));
            await Frames(4);
            CheckRound(Shape.Reverse, Shape.Down);
            panel.enabled = false; await GameSeconds(.4f); panel.enabled = true; await Frames(4);
            CheckRound(Shape.Reverse, Shape.Down);
            Check(_hack.TotalTime == 45 && progress.anchorMax.x < frozen &&
                Mathf.Abs(progress.anchorMax.x - _hack.TimeRemaining / 45) < .002f, "resumed bar uses initial duration of current session");

            _stage = "missing direction and recovery";
            var arrow = Field<HackingPanelGraphic>(panel.CurrentCard, "_direction");
            int warnings = 0;
            Application.LogCallback log = (message, stack, type) => { if (message.StartsWith("[HackingPanel]")) warnings++; };
            Application.logMessageReceived += log;
            try
            {
                Field(panel.CurrentCard, "_direction", null);
                await Frames(3); await Tap(Key.Digit1);
                Check(!panel.IsVisible && _hack.PresentedSession == Guid.Empty && _hack.ChainCount == 2 &&
                    warnings == 1, "missing direction revokes confirmation and reports once without blind selection");
            }
            finally { Field(panel.CurrentCard, "_direction", arrow); Application.logMessageReceived -= log; }
            await Frames(4);
            CheckRound(Shape.Reverse, Shape.Down);
            Check(_hack.ChainCount == 2, "hidden key is never replayed on repair");
            await Tap(Key.Digit1); CheckRound(Shape.None, Shape.Down, "0");
            CaptureCamera("descending");
            await Tap(Key.Digit1); CheckRound(Shape.Reverse, Shape.Up);
            await Tap(Key.Digit1); CheckRound(Shape.Reverse, Shape.Down);
            await Tap(Key.Digit5); CheckRound(Shape.Wild, Shape.Down);
            CaptureCamera("wild");

            _stage = "expanded pot and simultaneous deadlock";
            await Configure(4, total: 30, draws: new PanelDraws(new[] { 5, 10, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5 }, dead: 12));
            await Open();
            float previous = progress.anchorMax.x;
            for (int i = 1; i <= 12; i++)
            {
                await Tap(Key.Digit1);
                Check(_hack.IsActive && _hack.ChainCount == i && progress.anchorMax.x < previous &&
                    Mathf.Abs(progress.anchorMax.x - _hack.TimeRemaining / 30) < .003f, "bar tracks time through selection " + i);
                previous = progress.anchorMax.x;
                if (i == 3) { CheckRound(Shape.None, Shape.Down, "5"); CaptureCamera("descending-five"); }
                if (i < 10) continue;
                int overflow = i == 12 ? 1 : 0;
                var stats = Field<TMP_Text>(panel, "_stats");
                Check(_hack.BasePot == 10 && _hack.MaxPot == 11 && _hack.OverflowCount == overflow &&
                    stats.GetParsedText() == i + "/11 B10 +" + overflow &&
                    Field<TMP_Text>(panel, "_max").text == (i >= 11 ? "MAX" : ""), "expanded reward readout " + i + " " + stats.GetParsedText());
                CaptureCamera("chain-" + i);
            }
            Check(_hack.IsDeadlock && Field<TMP_Text>(panel, "_deadlock").text.StartsWith("DEADLOCK") &&
                Field<TMP_Text>(panel, "_time").text.EndsWith("s"), "deadlock alongside max and total time");
            var camera = _pose.RenderCamera;
            var original = camera.targetTexture;
            var narrow = new RenderTexture(800, 900, 24);
            try
            {
                narrow.Create(); camera.targetTexture = narrow;
                await Frames(4);
                Check(Mathf.Approximately(camera.aspect, 800f / 900f), "narrow deadlock capture uses correct projection");
                var stats = Field<TMP_Text>(panel, "_stats");
                var warning = Field<TMP_Text>(panel, "_deadlock");
                Check(stats.mesh.bounds.size.x <= stats.rectTransform.rect.width &&
                    warning.mesh.bounds.size.x <= warning.rectTransform.rect.width, "narrow max and deadlock text fits");
                SaveTexture(narrow, "narrow-deadlock");
            }
            finally { camera.targetTexture = original; narrow.Release(); UnityEngine.Object.Destroy(narrow); }
            await GameSeconds(2.1f);
            Check(!_hack.IsActive && _hack.Outcome.Kind == HackEndKind.DeadlockTimeout &&
                Field<TMP_Text>(panel, "_resultNumbers").text.Contains("OVERFLOW +1"), "automatic exit retains overflow");
        }
    }
}
