# 窗口预设过渡（示例）

> 这是**示例**，不是框架的一部分。框架只保留后端无关的契约 `IUITransition` / `IUITransitionProvider`（在 `Runtime/Services/UI/Models/IUITransition.cs`）；具体怎么实现过渡由项目按自己的 UI 后端决定。

## 为什么放在示例里

- 实现依赖 **UGUI** 的 `RectTransform` + `CanvasGroup`，对 UIToolkit / FairyGUI 后端不成立；
- 预设档的取舍（要几档、滑入距离、缩放比例）是产品口味，塞进框架只会变成要长期维护的公共 API；
- 契约已经足够表达「开窗/关窗各播一段、可被接管取消、可瞬时跳过」，实现属项目侧。

## 导入方式

把本目录整体复制到工程的 `Assets/` 下（例如 `Assets/Samples/UITransitionPreset/`），Unity 会生成 `.meta` 并编译进 `Assembly-CSharp`。

复制后确认两点：

1. 工程能访问 `Moirai.Atropos`（框架包已安装即可）；
2. 目标窗口预制体根节点是 `RectTransform`（UGUI 窗口默认满足）。

## 接线

窗口类实现 `IUITransitionProvider`，在 `OnViewReady` 里从视图根取组件：

```csharp
[Window(EUILayer.Popup)]
public sealed class ShopWindow : UIWindow, IUITransitionProvider
{
    private UGUIPresetTransitionBehaviour _transition;

    public IUITransition Transition => _transition;

    protected override void OnViewReady(IUIView view)
    {
        // UGUI 后端：根节点即预制体根
        _transition = (view as UGUIView)?.Root.GetUGUIPresetTransition();
    }
}
```

预制体根节点上挂 `UGUIPresetTransitionBehaviour`，在 Inspector 选开/关档位、时长、缓动（复用框架 `TweenUtility.EEase`，31 档）与是否吃时间缩放。

未实现 `IUITransitionProvider`、或根节点未挂组件时，开/关窗走瞬时档——行为与加过渡前一致。

## 档位

| 档位 | 关闭态 |
|---|---|
| `None` | 原始外观（瞬时） |
| `Fade` | 透明度 0 |
| `Scale` | 缩放 × `scaleFrom` |
| `FadeScale` | 透明度 0 + 缩放 × `scaleFrom` |
| `SlideFromBottom` / `Top` / `Left` / `Right` | 沿对应方向偏移一个自身尺寸（可用 `slideDistance` 覆盖） |
| `Toast` | 透明度 0 + 缩放 × `scaleFrom` + 上浮 32px |

档位只描述「关闭态」，开启态一律回到预制体作者的原始外观；播放起点取**当前实时外观**，因此中途被接管时不跳变。

## 换成别的后端

`UITransitionPresetMath` 是纯计算（档位 → 关闭态 → 按缓动插值），与渲染无关。给 UITK 用时，只需写一个 `IUITransition` 实现，把 `UITransitionVisualState` 的三个通道写进 `VisualElement.style`：

```csharp
element.style.opacity = state.Alpha;
element.style.translate = new Translate(state.Offset.x, state.Offset.y);
element.style.scale = new Scale(state.Scale);
```

FairyGUI 同理，映射到 `GObject.alpha` / `xy` / `scale`。档位语义与时长曲线全部复用，不必重写。
