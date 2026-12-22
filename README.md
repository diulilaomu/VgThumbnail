<p align="center">
  <img src="assets/logo.png" width="88" alt="VgThumbnail 蓝色宝石标志">
</p>
<h1 align="center">VgThumbnail · JCD 立体缩略图</h1>
<p align="center">在 Windows 资源管理器里直接看首饰模型，按款式找到需要的 JCD 文件。</p>
<p align="center">
  <a href="https://github.com/diulilaomu/VgThumbnail/raw/refs/heads/main/download/VgThumbnail-Setup.exe"><strong>下载 Windows x64 安装包</strong></a>
  · <a href="download/VgThumbnail-Setup.exe.sha256">SHA-256 校验值</a>
  · 版本 0.1.0
</p>

| 蓝宝石戒指 | 三色戒圈 | 宝石组合 | 纯曲线 |
| :---: | :---: | :---: | :---: |
| ![蓝宝石戒指](assets/sapphire.png) | ![三色戒圈](assets/bands.png) | ![宝石组合](assets/stones.png) | ![曲线花形](assets/curve.png) |

上图由 Windows 缩略图接口从四个[合成模型](examples/demo.rs)中实际提取。立体视角能同时看见戒圈厚度、宝石位置和侧面轮廓。只有曲线时，工具会画出线条。

## 安装和使用

1. 下载并运行 **VgThumbnail-Setup.exe**，按提示选一个独立的安装目录。只需这一个安装包。安装后可删除下载的安装包，请保留安装目录。
2. 打开包含 `.jcd` 文件的文件夹，在 **查看** 中选择 **大图标** 或 **超大图标**。
3. 首次打开时稍等片刻。之后 Windows 会复用缩略图缓存，模型保存更新后会重新取图。

**运行环境**为 64 位 Windows 和 .NET Framework 4.6.2 或更高版本。只为当前用户安装，无需启动 JewelCAD 或 VegaCAD。安装包尚未进行代码签名。

从开始菜单打开 **VgThumbnail**，可以选择文件或直接拖入一个 `.jcd` 预览。点击 **停用缩略图** 可恢复原来的缩略图关联，之后也能重新启用。要完整卸载，在 Windows **设置 → 应用 → 已安装的应用** 中搜索 **VgThumbnail**，选择 **卸载**。

## 文件与预览

- **只读**。直接读取 Windows 传入的模型数据，不保存原文件，不在模型旁生成 JPG 或 PNG，也不更改双击打开方式。
- **离线**。用 CPU 在内存中生成透明底缩略图，不上传模型，不启动常驻服务，不读取模型引用的外部材质文件。
- **视角**。使用固定斜上方立体视角，按可见几何自动居中。模型包含多件分散的零件时会一起显示。存在实体时省略辅助曲线。
- **范围**。支持常见的 JCD 曲线、样条曲面、面片网格、块、组和宝石引用。仅为 `.jcd` 注册，暂不处理 `.vg`、`.bak` 等其他格式。
- **精度**。根据材质名近似着色，使用简化切型、块几何和深度区间估算布尔结果。复杂孔位、嵌套减体、特殊切型及贴图可能与 CAD 中不同。缩略图适合找款，尺寸和工艺请在 CAD 中核对。
- **限制**。单文件上限为 64 MiB。空文件、全隐藏模型、数据损坏、暂不支持的内容或超出渲染预算时，系统可能只显示普通文件图标。

## 常见问题

| 现象 | 处理方法 |
| --- | --- |
| 所有文件都显示同一个图标 | 先确认管理窗口显示“已启用”，再切换到大图标。打开资源管理器的“文件夹选项 → 查看”，取消“始终显示图标，从不显示缩略图”。 |
| 刚装好或更新后仍显示旧图 | 按 F5 或重新打开文件夹。可在管理工具中预览同一文件，检查当前渲染结果。 |
| 只有某个文件没有图 | 将它拖入管理窗口。检查文件是否完整、有可见对象，是否超过大小上限。 |
| 想更换安装位置 | 先从系统中卸载，再重新安装到新目录。直接移动目录会使 Windows 找不到已注册的扩展。 |

## 校验下载

在安装包所在目录运行下列 PowerShell 命令，将输出与[随包校验值](download/VgThumbnail-Setup.exe.sha256)比对。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\VgThumbnail-Setup.exe
```

## 开发与验证

在 Windows x64 上准备 Rust 1.97 的 MSVC 工具链、Visual Studio C++ 构建工具、Windows SDK、PowerShell 7.2+、.NET Framework 4.x 的 x64 C# 编译器，以及 NSIS 3.13。将 `makensis.exe` 加入 PATH，或通过 `-MakeNSIS` 传入完整路径。

```powershell
pwsh -File .\build.ps1
```

产物为 `dist\VgThumbnail-Setup.exe`。只构建管理程序可加 `-ManagerOnly`，输出到 `target\VgThumbnail.exe`。Cargo 依赖已缓存时可加 `-Offline`。构建过程不会改动本机的缩略图关联。

| 目录 | 内容 |
| --- | --- |
| [src](src) | Rust 模型读取、曲面采样、光照、深度绘制和 Windows COM 接口 |
| [manager](manager) | 中文预览工具、图标打包、当前用户关联的备份和恢复 |
| [installer](installer) | NSIS 安装程序、开始菜单快捷方式和系统卸载入口 |
| [tests](tests) | 合成几何、异常输入、COM 生命周期、Windows 缩略图及缓存验证 |

```powershell
cargo fmt --all -- --check
cargo clippy --locked --release --all-targets -- -D warnings
cargo test --locked --release
```

完成构建并安装后，可运行以下检查。脚本使用 Windows 的 `IShellItemImageFactory` 强制请求缩略图，拒绝普通图标回退。检查覆盖 32、96、256、512 像素、中文路径、缓存命中及同名文件更新。每次只在 `verification` 的新目录中操作合成副本。

```powershell
pwsh -File .\tests\verify-shell.ps1
```

Windows 扩展实现了 [IThumbnailProvider](https://learn.microsoft.com/en-us/windows/win32/api/thumbcache/nf-thumbcache-ithumbnailprovider-getthumbnail) 和 `IInitializeWithStream`，保留 [Windows 的默认进程隔离和缓存机制](https://learn.microsoft.com/en-us/windows/win32/shell/thumbnail-providers)。安装只写当前用户的注册项。恢复关联前会检查当前处理器归属，保留其他工具后来设置的关联。

[第三方组件说明](THIRD-PARTY-NOTICES.txt) · [Logo 素材说明](assets/README.md)
