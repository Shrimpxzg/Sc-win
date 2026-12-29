# DogSC Windows

协作开发请看 [待实现功能与认领清单](待实现功能.md)，已实现行为和验证范围见 [交互核对](Windows/交互核对.md)。

DogSC 的 Windows 原生移植版，基于 [laogou717/dogsc](https://github.com/laogou717/dogsc) v0.4.3（`f57b469`）开发，使用 C# / WPF / .NET Framework 4.8 / FFmpeg / NAudio 实现录制、剪辑与导出。

界面参考社区 Electron 版 `0.1.2-win.1` 的视觉风格重新设计：浅灰底色、白色圆角卡片、琥珀色强调、阿里巴巴普惠体、统一的线性矢量图标，包含横向悬浮录制条、带悬浮工具栏与属性面板的编辑器、圆角时间线和导出设置对话框。

## 目录结构

```
Windows/                  Windows 源码、Studio.xaml、构建脚本与说明
Resources/
  AppIconMaster.png       应用图标源图
  Fonts/                  阿里巴巴普惠体 3.0（许可证见目录内）
  Support/Soundtrack/     内置配乐素材
LICENSE                   原项目与衍生代码的 MIT 许可证
```

## 快速开始

阅读 [Windows/README.md](Windows/README.md) 了解功能、使用方式、已知限制和测试情况。[社区版交互核对](Windows/交互核对.md) 按录制、工程库、剪辑与导出列出实现和验证范围。

在 `Windows` 目录执行：

```powershell
.\build.ps1 -Portable
.\build.ps1 -Test
```

需要 Windows 自带的 .NET Framework 4.8 编译器，以及 PATH 中带 libx264 / gdigrab 的 FFmpeg 与 FFprobe。当前最后一次完整回归 124 项全部通过（2026-12-29）。编译产物、FFmpeg 二进制和测试缓存不会提交到仓库。

## 许可证与致谢

- 原版 DogSC：Copyright (c) 2026 神烦老狗，MIT License，见 [LICENSE](LICENSE)。
- 界面视觉参考社区 Windows 版 `0.1.2-win.1`（MIT）的设计与交互，未复用其 Electron 运行时。
- 阿里巴巴普惠体 3.0 许可见 [Resources/Fonts/LICENSE.txt](Resources/Fonts/LICENSE.txt)。
- NAudio 1.10.0 使用 Microsoft Public License (Ms-PL)，见 [Windows/NAudio-LICENSE.txt](Windows/NAudio-LICENSE.txt)。
- FFmpeg / FFprobe 遵循其各自许可证，不随仓库分发。
