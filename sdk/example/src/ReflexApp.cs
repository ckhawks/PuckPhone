using System;
using PuckPhoneApps;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhoneExampleApp
{
    // A small game: custom drawing, Tick, and its own handling of the select key.
    class ReflexApp : PhoneApp
    {
        public float Best = float.MaxValue;

        public override string Name => "Reflex";
        public override string IconTop => "#ff5d6c";
        public override string IconBottom => "#a3123a";

        public override Action<Painter2D, float> PaintIcon => (painter, size) =>
        {
            painter.BeginPath();
            painter.Arc(new Vector2(size / 2, size / 2), size * 0.42f, 0f, 360f);
            painter.Fill();
        };

        public override PhoneScreen CreateScreen()
        {
            return new ReflexScreen(this);
        }
    }

    class ReflexScreen : PhoneScreen
    {
        enum State
        {
            Ready,
            Waiting,
            Go,
        }

        readonly ReflexApp app;
        State state = State.Ready;
        float timer;
        string message = "Press select to start";
        VisualElement puck;
        Label label;

        public ReflexScreen(ReflexApp app)
        {
            this.app = app;
        }

        protected override void Build()
        {
            Header("Reflex");
            float size = Mathf.Min(Size.x, Size.y) * 0.5f;
            puck = new VisualElement();
            puck.style.width = size;
            puck.style.height = size;
            puck.style.alignSelf = Align.Center;
            puck.style.marginTop = 30;
            puck.generateVisualContent += context =>
            {
                Painter2D painter = context.painter2D;
                painter.fillColor = state == State.Go ? GreenColor : RaisedColor;
                painter.BeginPath();
                painter.Arc(new Vector2(size / 2, size / 2), size / 2, 0f, 360f);
                painter.Fill();
            };
            Root.Add(puck);

            label = Text(message, 15, TextColor, bold: true);
            label.style.alignSelf = Align.Center;
            label.style.marginTop = 24;
            Root.Add(label);
        }

        protected override void Tick()
        {
            if (state == State.Ready)
            {
                return;
            }
            timer += Time.unscaledDeltaTime;
            if (state == State.Waiting && timer >= 0f)
            {
                Set(State.Go, "Now!");
                timer = 0f;
            }
        }

        protected override bool OnSelect()
        {
            switch (state)
            {
                case State.Ready:
                    timer = -UnityEngine.Random.Range(1.5f, 4f);
                    Set(State.Waiting, "Wait for green...");
                    break;
                case State.Waiting:
                    Set(State.Ready, "Too soon! Select to retry");
                    break;
                case State.Go:
                    app.Best = Mathf.Min(app.Best, timer);
                    Set(State.Ready, Mathf.RoundToInt(timer * 1000f) + " ms, best " + Mathf.RoundToInt(app.Best * 1000f) + " ms");
                    break;
            }
            Sound("tap");
            return true;
        }

        void Set(State next, string text)
        {
            state = next;
            message = text;
            label.text = text;
            puck.MarkDirtyRepaint();
        }
    }
}
