#if ENABLE_INPUT_SYSTEM
using System;
using System.Collections;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Moirai.Atropos.Input.Prompts
{
    /// <summary>
    /// 自定义 sprite 条目，用于根据设备使用不同的图标（例如，用于控制器图标）。
    /// </summary>
    [Serializable]
    public class DeviceGlyph
    {
        [Tooltip("设备类型")]
        [ValueDropdown(nameof(DeviceNames))]
        [SerializeField] private string m_DeviceName;

        /// <summary>设备类型。</summary>
        public string DeviceName => m_DeviceName;

        // ReSharper disable once InconsistentNaming
        private static readonly IEnumerable DeviceNames = new ValueDropdownList<string>()
        {
            { "Accelerometer", "Accelerometer" },
            { "Ambient Temperature Sensor", "AmbientTemperatureSensor" },
            { "Android Accelerometer", "AndroidAccelerometer" },
            { "Android Ambient Temperature", "AndroidAmbientTemperature" },
            { "Android Game Rotation Vector", "AndroidGameRotationVector" },
            { "Android Gamepad", "AndroidGamepad" },
            { "Android Gamepad With Dpad Axes", "AndroidGamepadWithDpadAxes" },
            { "Android Gamepad With Dpad Buttons", "AndroidGamepadWithDpadButtons" },
            { "Android Gravity Sensor", "AndroidGravitySensor" },
            { "Android Gyroscope", "AndroidGyroscope" },
            { "Android Hinge Angle", "AndroidHingeAngle" },
            { "Android Joystick", "AndroidJoystick" },
            { "Android Light Sensor", "AndroidLightSensor" },
            { "Android Linear Acceleration Sensor", "AndroidLinearAccelerationSensor" },
            { "Android Magnetic Field Sensor", "AndroidMagneticFieldSensor" },
            { "Android Pressure Sensor", "AndroidPressureSensor" },
            { "Android Proximity", "AndroidProximity" },
            { "Android Relative Humidity", "AndroidRelativeHumidity" },
            { "Android Rotation Vector", "AndroidRotationVector" },
            { "Android Step Counter", "AndroidStepCounter" },
            { "Attitude Sensor", "AttitudeSensor" },
            { "Daydream Controller", "DaydreamController" },
            { "Daydream HMD", "DaydreamHMD" },
            { "Dual Sense Gamepad HID", "DualSenseGamepadHID" },
            { "Dual Sense Gampadi OS", "DualSenseGampadiOS" },
            { "Dual Shock 3 Gamepad HID", "DualShock3GamepadHID" },
            { "Dual Shock 4 Gamepad Android", "DualShock4GamepadAndroid" },
            { "Dual Shock 4 Gamepad HID", "DualShock4GamepadHID" },
            { "Dual Shock 4 Gampadi OS", "DualShock4GampadiOS" },
            { "Dual Shock Gamepad", "DualShockGamepad" },
            { "Fast Keyboard", "FastKeyboard" },
            { "Fast Mouse", "FastMouse" },
            { "Fast Touchscreen", "FastTouchscreen" },
            { "Gamepad", "Gamepad" },
            { "Gear VR Tracked Controller", "GearVRTrackedController" },
            { "Gravity Sensor", "GravitySensor" },
            { "Gyroscope", "Gyroscope" },
            { "Handed Vive Tracker", "HandedViveTracker" },
            { "HID", "HID" },
            { "Hinge Angle", "HingeAngle" },
            { "Hololens Hand", "HololensHand" },
            { "Humidity Sensor", "HumiditySensor" },
            { "Input Device", "InputDevice" },
            { "IOS Game Controller", "iOSGameController" },
            { "IOS Step Counter", "iOSStepCounter" },
            { "Joystick", "Joystick" },
            { "Keyboard", "Keyboard" },
            { "Light Sensor", "LightSensor" },
            { "Linear Acceleration Sensor", "LinearAccelerationSensor" },
            { "Magnetic Field Sensor", "MagneticFieldSensor" },
            { "Mouse", "Mouse" },
            { "Nimbus Gamepad Hid", "NimbusGamepadHid" },
            { "Oculus HMD", "OculusHMD" },
            { "Oculus HMD Extended", "OculusHMDExtended" },
            { "Oculus Remote", "OculusRemote" },
            { "Oculus Touch Controller", "OculusTouchController" },
            { "Oculus Tracking Reference", "OculusTrackingReference" },
            { "Open VR Controller WMR", "OpenVRControllerWMR" },
            { "Open VR Oculus Touch Controller", "OpenVROculusTouchController" },
            { "Open VRHMD", "OpenVRHMD" },
            { "Pen", "Pen" },
            { "Pointer", "Pointer" },
            { "Pressure Sensor", "PressureSensor" },
            { "Proximity Sensor", "ProximitySensor" },
            { "Sensor", "Sensor" },
            { "Step Counter", "StepCounter" },
            { "Switch Pro Controller HID", "SwitchProControllerHID" },
            { "Touchscreen", "Touchscreen" },
            { "Tracked Device", "TrackedDevice" },
            { "Vive Lighthouse", "ViveLighthouse" },
            { "Vive Tracker", "ViveTracker" },
            { "Vive Wand", "ViveWand" },
            { "Web GL Gamepad", "WebGLGamepad" },
            { "Web GL Joystick", "WebGLJoystick" },
            { "WMR Spatial Controller", "WMRSpatialController" },
            { "WMRHMD", "WMRHMD" },
            { "X Input Controller", "XInputController" },
            { "X Input Controller Windows", "XInputControllerWindows" },
            { "Xbox One Gamepad Android", "XboxOneGamepadAndroid" },
            { "Xbox One Gampadi OS", "XboxOneGampadiOS" },
            { "XR Controller", "XRController" },
            { "XR Controller With Rumble", "XRControllerWithRumble" },
            { "XRHMD", "XRHMD" },
        };

        [Tooltip("设备图标")]
        [SerializeField] private Sprite m_DeviceSprite;

        /// <summary>设备图标。</summary>
        public Sprite DeviceSprite => m_DeviceSprite;
    }
}
#endif
