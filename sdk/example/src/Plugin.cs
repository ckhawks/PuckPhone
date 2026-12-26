using PuckPhoneApps;

namespace PuckPhoneExampleApp
{
    public class Plugin : IPuckPlugin
    {
        PhoneApp notes;
        PhoneApp reflex;

        public bool OnEnable()
        {
            notes = new NotesApp();
            reflex = new ReflexApp();
            PhoneApps.Register(notes);
            PhoneApps.Register(reflex);
            return true;
        }

        public bool OnDisable()
        {
            PhoneApps.Unregister(notes);
            PhoneApps.Unregister(reflex);
            return true;
        }
    }
}
