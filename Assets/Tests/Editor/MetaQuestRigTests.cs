using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// The TEST scene carries Meta's OVRCameraRig around the observatory camera, and the headset
    /// panels stay level and readable.
    /// </summary>
    public sealed class MetaQuestRigTests
    {
        private static Type RigType => Type.GetType("OVRCameraRig, Oculus.VR");
        private static Type ManagerType => Type.GetType("OVRManager, Oculus.VR");
        private static Type ControllerHelperType => Type.GetType("OVRControllerHelper, Oculus.VR");
        private static Type PanelPoseType => Type.GetType("VrPanelPose, Assembly-CSharp");

        [Test]
        public void TestSceneWrapsTheObservatoryCameraInTheMetaRig()
        {
            Assert.That(RigType, Is.Not.Null, "Falta el paquete com.meta.xr.sdk.core.");
            EditorSceneManager.OpenScene("Assets/Scenes/test.unity");

            Camera camera = Camera.main;
            Assert.That(camera, Is.Not.Null);
            Assert.That(camera.name, Is.EqualTo("CenterEyeAnchor"));
            Assert.That(camera.GetComponent(Type.GetType("StarDetailController, Assembly-CSharp")), Is.Not.Null);
            Assert.That(camera.GetComponent<AudioListener>(), Is.Not.Null);

            Component rig = camera.GetComponentInParent(RigType);
            Assert.That(rig, Is.Not.Null);
            Assert.That(camera.transform.parent.name, Is.EqualTo("TrackingSpace"));
            Assert.That(camera.transform.parent.parent, Is.EqualTo(rig.transform));
            // The rig resets its anchors when it wakes, so its root must hold the desktop eyes.
            Assert.That(rig.transform.position.y, Is.EqualTo(1.6f).Within(1e-3f));
            Assert.That(Vector3.Angle(rig.transform.up, Vector3.up), Is.LessThan(0.01f));

            Assert.That(UnityEngine.Object.FindObjectsByType(ManagerType, FindObjectsInactive.Include).Length, Is.EqualTo(1));
            Component manager = rig.GetComponent(ManagerType);
            Assert.That(manager, Is.Not.Null);
            FieldInfo origin = ManagerType.GetField("_trackingOriginType", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(origin.GetValue(manager).ToString(), Is.EqualTo("FloorLevel"));

            // One enabled camera only: the rig's per-eye cameras stay off.
            int enabledCameras = 0;
            foreach (Camera candidate in rig.GetComponentsInChildren<Camera>(true))
            {
                enabledCameras += candidate.enabled ? 1 : 0;
            }

            Assert.That(enabledCameras, Is.EqualTo(1));
        }

        [Test]
        public void TestSceneShowsBothTouchControllers()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/test.unity");
            Component rig = Camera.main.GetComponentInParent(RigType);
            Component[] helpers = rig.GetComponentsInChildren(ControllerHelperType, true);
            Assert.That(helpers.Length, Is.EqualTo(2));

            FieldInfo controller = ControllerHelperType.GetField("m_controller");
            string[] controllers = { controller.GetValue(helpers[0]).ToString(), controller.GetValue(helpers[1]).ToString() };
            Assert.That(controllers, Is.EquivalentTo(new[] { "LTouch", "RTouch" }));
            foreach (Component helper in helpers)
            {
                string anchor = helper.transform.parent.name;
                Assert.That(anchor, Is.EqualTo(controller.GetValue(helper).ToString() == "LTouch" ? "LeftControllerAnchor" : "RightControllerAnchor"));
            }
        }

        [Test]
        public void HeadsetPanelsStayLevelWhenTheHeadTilts()
        {
            Assert.That(PanelPoseType, Is.Not.Null);
            MethodInfo facing = PanelPoseType.GetMethod("FacingRotation");
            MethodInfo inView = PanelPoseType.GetMethod("PositionInView");
            GameObject head = new GameObject("Head");
            try
            {
                // Head looking ahead and a little up, rolled 25° to one side.
                head.transform.SetPositionAndRotation(new Vector3(0f, 1.5f, 0f), Quaternion.Euler(-10f, 30f, 25f));
                Vector3 position = (Vector3)inView.Invoke(null, new object[] { head.transform, new Vector2(0.4f, -0.2f), 1.1f });
                Quaternion rotation = (Quaternion)facing.Invoke(null, new object[] { position, head.transform });

                Vector3 panelRight = rotation * Vector3.right;
                Assert.That(Mathf.Abs(panelRight.y), Is.LessThan(1e-3f), "El panel no debe rodar con la cabeza.");
                Assert.That(Vector3.Dot(rotation * Vector3.forward, (position - head.transform.position).normalized), Is.GreaterThan(0.999f));
                // The offset is measured without the roll: the panel stays right of and below the view.
                Vector3 local = position - head.transform.position;
                Vector3 levelRight = Vector3.Cross(Vector3.up, head.transform.forward).normalized;
                Assert.That(Vector3.Dot(local, levelRight), Is.EqualTo(0.4f).Within(1e-3f));

                // Straight up at the zenith the rotation is still well defined.
                head.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                position = (Vector3)inView.Invoke(null, new object[] { head.transform, Vector2.zero, 1f });
                rotation = (Quaternion)facing.Invoke(null, new object[] { position, head.transform });
                Assert.That(float.IsNaN(rotation.x), Is.False);
                Assert.That(Vector3.Dot(rotation * Vector3.forward, Vector3.up), Is.GreaterThan(0.999f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(head);
            }
        }
    }
}
