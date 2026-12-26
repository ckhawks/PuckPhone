using System.Collections.Generic;
using PuckPhoneApps;

namespace PuckPhoneExampleApp
{
    // A list app: rows, typing, a second screen, a badge.
    class NotesApp : PhoneApp
    {
        // Lives on the app, so notes survive closing the screen (not restarting the game).
        public readonly List<string> Notes = new List<string>();

        public override string Name => "Notes";
        public override string IconTop => "#ffd84a";
        public override string IconBottom => "#f0a51e";
        public override int Badge => Notes.Count;

        public override PhoneScreen CreateScreen()
        {
            return new NotesScreen(this);
        }
    }

    class NotesScreen : PhoneScreen
    {
        readonly NotesApp app;

        public NotesScreen(NotesApp app)
        {
            this.app = app;
        }

        protected override void Build()
        {
            Header("Notes");
            Row("New note", "Type something to remember", action: () => Type("Write a note", Add), key: "new");
            Section("Your notes");
            if (app.Notes.Count == 0)
            {
                Note("Nothing here yet");
            }
            foreach (string note in app.Notes)
            {
                Row(note, action: () => Push(new NoteScreen(app, note)));
            }
        }

        void Add(string text)
        {
            if (text.Trim() == "")
            {
                return;
            }
            app.Notes.Add(text.Trim());
            app.RefreshBadge();
            Sound("send");
            Rebuild();
        }
    }

    class NoteScreen : PhoneScreen
    {
        readonly NotesApp app;
        readonly string note;

        public NoteScreen(NotesApp app, string note)
        {
            this.app = app;
            this.note = note;
        }

        protected override void Build()
        {
            Header("Note");
            Row("Delete", note, action: () =>
            {
                app.Notes.Remove(note);
                app.RefreshBadge();
                app.Notify("Note deleted");
                Pop();
            });
        }
    }
}
