using System.Collections.Generic;
using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

/// <summary>
/// Removes the location permissions from Quest builds. Unity adds them because
/// LocalSkyController references Input.location for an explicit "use my location" request, but no
/// screen offers that request yet, the headset has no GPS, and the observatory collects no data
/// about the children who use it. Without the permission the system never shows a location prompt
/// in the headset. Remove this class once a location button exists.
/// </summary>
public sealed class QuestManifestCleanup : IPostGenerateGradleAndroidProject
{
    private const string AndroidNamespace = "http://schemas.android.com/apk/res/android";
    private const string ToolsNamespace = "http://schemas.android.com/tools";

    private static readonly string[] RemovedPermissions =
    {
        "android.permission.ACCESS_FINE_LOCATION",
        "android.permission.ACCESS_COARSE_LOCATION"
    };

    // After Unity and the Meta XR SDK have written their entries.
    public int callbackOrder => 1000;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        if (!File.Exists(manifestPath))
        {
            return;
        }

        XmlDocument document = new XmlDocument();
        document.Load(manifestPath);
        XmlElement manifest = document.DocumentElement;
        if (manifest == null)
        {
            return;
        }

        if (string.IsNullOrEmpty(manifest.GetAttribute("xmlns:tools")))
        {
            XmlAttribute declaration = document.CreateAttribute("xmlns", "tools", "http://www.w3.org/2000/xmlns/");
            declaration.Value = ToolsNamespace;
            manifest.Attributes.Append(declaration);
        }

        foreach (string permission in RemovedPermissions)
        {
            List<XmlElement> declared = new List<XmlElement>();
            foreach (XmlNode child in manifest.ChildNodes)
            {
                if (child is XmlElement element && element.Name == "uses-permission"
                    && element.GetAttribute("name", AndroidNamespace) == permission)
                {
                    declared.Add(element);
                }
            }

            foreach (XmlElement element in declared)
            {
                manifest.RemoveChild(element);
            }

            // Also drops it if a library manifest brings it in during the merge.
            XmlElement removal = document.CreateElement("uses-permission");
            XmlAttribute name = document.CreateAttribute("android", "name", AndroidNamespace);
            name.Value = permission;
            removal.Attributes.Append(name);
            XmlAttribute node = document.CreateAttribute("tools", "node", ToolsNamespace);
            node.Value = "remove";
            removal.Attributes.Append(node);
            manifest.PrependChild(removal);
        }

        document.Save(manifestPath);
        Debug.Log("Quest: permisos de ubicación retirados del manifiesto (la app no los usa).");
    }
}
