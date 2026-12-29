using System;
using System.Reflection;

namespace BladeControl.Services
{
    public class UpdateService
    {
        public const string DefaultManifestUrl = "";

        public static string CurrentVersion
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v == null) return "1.1.0";
                if (v.Build == 0 && v.Revision == 0) return string.Format("{0}.{1}", v.Major, v.Minor);
                if (v.Revision == 0) return string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build);
                return string.Format("{0}.{1}.{2}.{3}", v.Major, v.Minor, v.Build, v.Revision);
            }
        }

        public UpdateService(Action<string, string, bool> logger)
        {
            // Standalone offline utility; no outbound network requests.
        }
    }
}
