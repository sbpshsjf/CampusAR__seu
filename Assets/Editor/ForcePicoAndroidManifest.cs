using System.IO;
using System.Xml;
using UnityEditor.Android;

public sealed class ForcePicoAndroidManifest : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 10000;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        var manifestPath = Path.Combine(path, "src/main/AndroidManifest.xml");
        if (!File.Exists(manifestPath))
            return;

        var document = new XmlDocument();
        document.Load(manifestPath);

        const string androidNamespace = "http://schemas.android.com/apk/res/android";
        var activity = document.SelectSingleNode(
            "//activity[@android:name='com.unity3d.player.UnityPlayerActivity']",
            CreateNamespaceManager(document, androidNamespace)) as XmlElement;
        if (activity == null)
            return;

        activity.SetAttribute("screenOrientation", androidNamespace, "landscape");
        activity.SetAttribute("hardwareAccelerated", androidNamespace, "true");

        // The PICO manifest merger can leave UnityPlayerActivity without the
        // launcher filter. Without MAIN/LAUNCHER Android installs the APK but
        // the headset has no activity that it can start.
        var intentFilter = activity.SelectSingleNode("intent-filter") as XmlElement;
        if (intentFilter == null)
        {
            intentFilter = document.CreateElement("intent-filter");
            activity.AppendChild(intentFilter);
        }

        EnsureIntentElement(document, intentFilter, "action", "android.intent.action.MAIN", androidNamespace);
        EnsureIntentElement(document, intentFilter, "category", "android.intent.category.LAUNCHER", androidNamespace);
        document.Save(manifestPath);
    }

    private static void EnsureIntentElement(XmlDocument document, XmlElement intentFilter,
        string elementName, string value, string androidNamespace)
    {
        foreach (XmlNode node in intentFilter.ChildNodes)
        {
            if (node is XmlElement element && element.LocalName == elementName &&
                element.GetAttribute("name", androidNamespace) == value)
                return;
        }

        var child = document.CreateElement(elementName);
        child.SetAttribute("name", androidNamespace, value);
        intentFilter.AppendChild(child);
    }

    private static XmlNamespaceManager CreateNamespaceManager(XmlDocument document, string androidNamespace)
    {
        var manager = new XmlNamespaceManager(document.NameTable);
        manager.AddNamespace("android", androidNamespace);
        return manager;
    }
}
