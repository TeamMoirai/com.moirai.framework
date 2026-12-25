#if ENABLE_INPUT_SYSTEM
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using MAtropos = Moirai.Atropos;
using Inp = Moirai.Atropos.Input;

namespace Service.Input
{
    /// <summary>
    /// 输入热路径托管分配门禁：缓存命中后的轮询与批量状态重置必须零 GC 分配。
    /// </summary>
    [TestFixture]
    public sealed class InputHotPathAllocationTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<UnityEngine.Object> _assets = new List<UnityEngine.Object>();
        private Gamepad _gamepad;

        [TearDown]
        public void TearDown()
        {
            if (_gamepad != null && _gamepad.added) InputSystem.RemoveDevice(_gamepad);
            _gamepad = null;

            for (int i = 0; i < _objects.Count; i++)
            {
                if (_objects[i] != null) UnityEngine.Object.DestroyImmediate(_objects[i]);
            }
            _objects.Clear();

            for (int i = 0; i < _assets.Count; i++)
            {
                if (_assets[i] != null) UnityEngine.Object.DestroyImmediate(_assets[i]);
            }
            _assets.Clear();
            Inp.UIMobileInputRegistry.ResetStaticsForDomainReloadDisabled();
        }

        [UnityTest]
        public IEnumerator UIMobileReset_RepeatedCalls_AllocateZeroBytes()
        {
            Inp.UIMobileInputRegistry.ResetStaticsForDomainReloadDisabled();
            for (int i = 0; i < 8; i++)
            {
                var go = new GameObject("btn-" + i);
                _objects.Add(go);
                var button = go.AddComponent<Inp.InputButton>();
                button.m_ActionName = "Fire" + i;
                Inp.UIMobileInputRegistry.Register(button);
            }

            var handler = new Inp.UIMobileInputBackend();
            ((MAtropos.IServiceLifecycle)handler).Initialize();
            try
            {
                for (int i = 0; i < 16; i++) handler.ResetAllInputStates();
                yield return null;

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 128; i++) handler.ResetAllInputStates();
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                Assert.AreEqual(0L, allocated, "批量重置虚拟输入不得因接口枚举装箱产生 GC 分配");
            }
            finally
            {
                ((MAtropos.IServiceLifecycle)handler).Destroy();
            }
        }

        [UnityTest]
        public IEnumerator InputSystemActiveQueries_WarmCache_AllocateZeroBytes()
        {
            _gamepad = InputSystem.AddDevice<Gamepad>();
            InputSystem.QueueStateEvent(_gamepad, new GamepadState { leftStick = new Vector2(0.5f, -0.25f), leftTrigger = 0.75f });
            InputSystem.Update();

            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            _assets.Add(asset);
            var map = new InputActionMap("Player");
            map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            map.AddAction("Move", InputActionType.Value, "<Gamepad>/leftStick", expectedControlLayout: "Vector2");
            map.AddAction("Throttle", InputActionType.Value, "<Gamepad>/leftTrigger", expectedControlLayout: "Axis");
            asset.AddActionMap(map);

            var handler = new Inp.UnityInputSystemBackend { m_InputActions = asset };
            ((MAtropos.IServiceLifecycle)handler).Initialize();
            try
            {
                for (int i = 0; i < 16; i++)
                {
                    handler.GetBool("Jump", "Player");
                    handler.GetVector2("Move", "Player");
                    handler.GetVector2("Player/Move");
                    handler.GetFloat("Throttle", "Player");
                }
                yield return null;

                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 1000; i++)
                {
                    handler.GetBool("Jump", "Player");
                    handler.GetVector2("Move", "Player");
                    handler.GetVector2("Player/Move");
                    handler.GetFloat("Throttle", "Player");
                }
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                Assert.AreEqual(0L, allocated, "缓存命中与活跃值读取热路径必须零托管分配");
            }
            finally
            {
                ((MAtropos.IServiceLifecycle)handler).Destroy();
            }
        }
    }
}
#endif
