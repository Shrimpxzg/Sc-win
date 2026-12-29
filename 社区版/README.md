# DogSC 社区版参考副本（Windows / Electron）

本目录是 DogSC 社区 Windows 适配版 `0.1.2-win.1` 的只读参考副本，用于对照其界面设计、交互和 JS 实现。它**不是**本仓库 Windows 原生版（`Windows/`，C# / WPF）的构建依赖，运行时也不会引用这里的任何文件。

## 来源与许可

- 原版 DogSC 作者：神烦老狗（[laogou717/dogsc](https://github.com/laogou717/dogsc)），MIT 许可证。
- 社区 Windows 适配版：`package.json` 标注 `dogsc-windows 0.1.2-win.1`，MIT 许可证；技术栈为 Electron + JavaScript + FFmpeg + WebCodecs + Koffi。
- 本目录由本地完整安装包 `D:\安装包\dogsc` 直接复制整理，未修改任何文件。

## 目录内容

```text
社区版/
├─ mac/
│  └─ DogSC-v0.1.2-macOS.dmg                 # 社区版附带的 macOS 安装镜像
└─ win/
   └─ DogSC-win32-x64/
      └─ DogSC-win32-x64/                     # Electron 应用目录（已解压）
         ├─ resources/app.asar                # 应用源码包（JS / HTML / CSS / 截图，可解包阅读）
         ├─ resources/Resources/              # 图标、字体 AlibabaPuHuiTi、配乐 Support、本地化文件
         ├─ LICENSES.chromium.html            # Electron / Chromium 许可证
         └─ locales/、*.dll、*.pak、*.dat 等    # Electron 运行时资源
```

查看源码：`resources/app.asar` 可用 Node.js 直接按 ASAR 格式解包，重点文件为 `src/renderer/*`（界面与编辑器）、`src/core/*`（时间线 / 缩放等算法）、`src/main/*`（录制与 FFmpeg 调用）。

## 入库时省略的文件

GitHub 限制单个文件不超过 100 MB，以下两个超过限制的文件**没有提交到本仓库**，已在仓库根目录 `.gitignore` 中忽略：

| 文件 | 大小 | 说明 |
| --- | ---: | --- |
| `win/DogSC-win32-x64/DogSC-win32-x64/DogSC.exe` | 235.1 MB | Electron 可执行主程序 |
| `win/DogSC-win32-x64.zip` | 174.7 MB | Windows 版压缩包，内容与上面解压目录重复 |

因此本目录中的 Windows 版**不能直接运行**，仅用于阅读源码、界面和资源参考。需要运行或获取完整文件时，请使用本机原始位置 `D:\安装包\dogsc` 或社区发布渠道；本机原件保持完整未改动。

## 使用约束

- 本目录只读参考，不要修改其中的文件，也不要把它接入 `Windows/` 的构建或运行流程。
- 界面与功能开发以 macOS 最新原版为功能依据，视觉与交互细节可参考本目录中的社区版截图和样式（`common.css`、`editor.css`、`recorder.html` 等）。
- 再分发时请保留原版署名、MIT 许可与 Electron / Chromium 的许可证文件。
