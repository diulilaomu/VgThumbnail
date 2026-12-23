<p align="center">
  <img src="assets/logo.png" width="88" alt="VgThumbnail 蓝色宝石标志">
</p>
<h1 align="center">VgThumbnail · JCD 立体缩略图</h1>
<p align="center">在 Windows 资源管理器里直接看首饰模型，按款式找到需要的 JCD 文件。</p>
<p align="center">
  <a href="https://github.com/diulilaomu/VgThumbnail/raw/refs/heads/main/download/VgThumbnail-Setup.exe"><strong>下载 Windows x64 安装包</strong></a>
  · <a href="download/VgThumbnail-Setup.exe.sha256">SHA-256 校验值</a>
  · 版本 1.4.0
  · <a href="LICENSE">Apache-2.0</a>
</p>

| 蓝宝石戒指 | 三色戒圈 | 宝石组合 | 纯曲线 |
| :---: | :---: | :---: | :---: |
| ![蓝宝石戒指](assets/sapphire.png) | ![三色戒圈](assets/bands.png) | ![宝石组合](assets/stones.png) | ![曲线花形](assets/curve.png) |

上图由 Windows 缩略图接口从四个[合成模型](examples/demo.rs)中实际提取。立体视角能同时看见戒圈厚度、宝石位置和侧面轮廓。只有曲线时，工具会画出线条。

## 安装和使用

1. 双击 **VgThumbnail-Setup.exe**，按 Windows 提示确认管理员权限或输入管理员凭据。安装位置固定为 `%ProgramFiles%\VgThumbnail`。一个安装包即可供这台电脑上的所有账户使用。
2. 打开包含 `.jcd` 文件的文件夹，在 **查看** 中选择 **大图标** 或 **超大图标**。
3. 首次打开时稍等片刻。之后 Windows 会复用缩略图缓存，模型保存更新后会重新取图。

**运行环境**为 Windows x64 和 .NET Framework 4.6.2 或更高版本。无需安装 JewelCAD、VegaCAD 或开发工具。换电脑时只需复制安装包，在新电脑上重新运行。安装、卸载、启用、停用和修复系统组件需要管理员权限。查看和预览模型可用普通账户。安装包尚未进行代码签名。

从开始菜单打开 **VgThumbnail (x64)**，选择或拖入一个 `.jcd` 文件即可预览。**停用缩略图（管理员）** 会恢复之前的系统缩略图关联，之后可以重新启用。在 Windows 的应用列表中卸载 **VgThumbnail · JCD 立体缩略图 (x64 系统版)** 可移除系统版程序。

### 升级、重装和清理预览

如果已使用系统版，关闭管理窗口后直接运行新安装包即可。**升级或重装同一版本都会触发重建**，无需修改 JCD 文件或清空 Windows 缓存。

| 操作 | 处理范围 |
| --- | --- |
| 安装或重装 | 扫描本机固定磁盘，重新生成当前账户已缓存的 JCD 预览。没有预览的模型仍在打开文件夹时按需生成。 |
| 停用缩略图 | 停止系统级 JCD 取图，移除管理窗口中的预览，并检查本机固定磁盘，按文件清理当前账户的 JCD 缓存。 |
| 按文件夹生成缩略图 | 为所选目录及子目录中的 JCD 预先生成缩略图。可用于共享盘或无法自动取图的电脑。 |
| 按文件夹清理 JCD 预览 | 停用后可用。用于补清共享盘、移动硬盘或先前无权访问的目录。 |

缓存按 Windows 账户保存。安装后若没有可用的桌面会话，请从开始菜单打开管理工具。其他账户首次打开管理工具时也会处理待重建的预览。扫描可中止，跳过目录链接、离线占位文件和无权读取的目录。移走或已删除的文件无法按原路径清理。若其他程序已接管 JCD 缩略图，工具会停止清理并提示检查关联。

清理采用 Windows 的[单文件取图接口](https://learn.microsoft.com/en-us/windows/win32/api/thumbcache/nf-thumbcache-ithumbnailcache-getthumbnail)，先查询缓存，停用后请求重新提取，再验证旧图已失效。不会删除共享缓存库、修改模型时间、清除照片和视频缩略图或强制关闭资源管理器。

### 从 0.1.0 或 0.1.1 升级

建议先在原 Windows 账户中卸载旧版，再安装 1.4.0。已经安装系统版时，可以在应用列表按版本号卸载旧版。两个版本有独立的卸载入口。其他账户若也装过个人版，请在那些账户中分别检查。

若检测到旧版注册，可在 **VgThumbnail (x64) → 检测与修复** 中选择 **清理旧版关联**。它仅移除本账户中由旧版保存的注册信息，保留旧版文件，之后仍可通过应用列表卸载旧版。

## 管理窗口有预览，文件夹里没有图

1.4 使用 64 位系统级注册。微软说明，关闭 UAC 且程序以管理员权限运行时，COM 会[忽略当前用户的注册](https://learn.microsoft.com/en-us/windows/win32/sysinfo/merged-view-of-hkey-classes-root)。升级无需更改 UAC 设置。请从日常使用的账户运行以下检测。

1. 打开 **VgThumbnail (x64) → 检测与修复**。程序会用内置戒指模型分别检查本地渲染和 Windows 取图。如果提示系统注册不完整或插件 COM 类未注册，请点击 **管理员修复** 并授权。
2. 如果提示“Windows 仅显示图标”，点击 **开启系统缩略图**。确认后会影响当前账户的所有文件类型。出现系统策略限制时，请联系电脑管理员。工具不会修改策略。
3. 如果检测通过，将出问题的 JCD 拖入管理窗口，点击 **刷新此文件的缩略图**。返回文件夹，选择 **大图标**，按 **F5**。此操作只请求 Windows 重新提取当前文件的缩略图，保留其他文件的缓存。
4. 若仍无图，在同一窗口再次打开 **检测与修复 → 复制检测结果**。反馈时请注明文件在本地还是共享盘。报告包含系统版本、注册状态、取图错误码和最近一次单文件刷新的结果，不含文件名、路径或模型数据。

**错误 0x80040154** 表示 [COM 类未注册](https://learn.microsoft.com/en-us/windows/win32/com/com-error-codes-1)。插件和缓存能单独启动时，程序还会检查系统实际选择的处理程序、文件图像接口、PNG 对照图，以及默认宿主、独立宿主、工具辅助进程三条 JCD 取图路径。

- 若检测提示可以预先生成，请点击 **按文件夹生成**，选择模型目录。完成后回到资源管理器按 **F5**。新增或修改文件后可再次生成。此方法利用单独的辅助进程和 Windows 缓存，保留资源管理器的隔离设置。
- 若提示实际关联不匹配，请先确认当前账户有没有安装其他 JCD 缩略图工具。若 Windows 缓存或 PNG 对照图也失败，请保留检测结果，请管理员检查系统组件。

## 文件与预览

**幽灵物件过滤**在读取 JCD 后、计算模型范围和绘制前执行。程序解析带符号的图层、父组和减体组状态，跳过游离物件与空壳曲面。对不超过 1024 个控制点的曲面，同层至少 8 个副本、控制网格一致且世界重心重合时，才会进一步判断是否为叠合残片。具有足够体积的实体受到保护。规则保留不同位置的阵列件，不会仅凭图层编号高或数量少隐藏正常物件。过滤只影响预览，不清理或改写源文件。

- **只读**。直接读取 Windows 传入的模型数据，不保存原文件，不在模型旁生成 JPG 或 PNG，也不更改双击打开方式。
- **离线**。用 CPU 在内存中生成透明底缩略图，不上传模型，不启动常驻服务，不读取模型引用的外部材质文件。
- **视角**。使用固定斜上方立体视角，按可见几何自动居中。模型包含多件分散的零件时会一起显示。存在实体时省略辅助曲线。
- **范围**。支持常见的 JCD 曲线、样条曲面、面片网格、块、组和宝石引用。仅为 `.jcd` 注册，暂不处理 `.vg`、`.bak` 等其他格式。
- **精度**。根据材质名近似着色，使用简化切型、块几何和深度区间估算布尔结果。复杂孔位、嵌套减体、特殊切型及贴图可能与 CAD 中不同。缩略图适合找款，尺寸和工艺请在 CAD 中核对。
- **限制**。单文件上限为 64 MiB。空文件、全隐藏模型、数据损坏、暂不支持的内容或超出渲染预算时，系统可能只显示普通文件图标。

## 常见问题

| 现象 | 处理方法 |
| --- | --- |
| 本地能看到，共享盘看不到 | 将同一个文件复制到本地文件夹对比。查看检测结果中是否有“禁用共享盘缩略图”的提示。 |
| 显示“其他程序已接管缩略图” | 工具会保留后来设置的处理程序。确认要切换回来时，在管理窗口先停用再启用。 |
| 只有某个文件没有图 | 将它拖入管理窗口。检查文件是否完整、有可见对象，是否超过大小上限。 |
| 想更换安装位置 | 系统组件使用固定的受保护目录。请勿移动已安装的程序或 runtime 文件夹。 |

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
| [manager](manager) | 中文预览工具、图标打包、系统关联的备份和恢复、旧版注册清理 |
| [installer](installer) | NSIS 安装程序、开始菜单快捷方式和系统卸载入口 |
| [tests](tests) | 合成几何、异常输入、COM 生命周期、Windows 缩略图及缓存验证 |

```powershell
cargo fmt --all -- --check
cargo clippy --locked --release --all-targets -- -D warnings
cargo test --locked --release
```

构建后运行 `pwsh -File .\tests\verify-registration.ps1`，可检查安装包权限清单、注册备份与恢复、旧版迁移及 COM 错误分类。注册读写仅使用独立的临时测试项。

完成安装后，可运行以下检查。脚本使用 Windows 的 `IShellItemImageFactory` 强制请求缩略图，拒绝普通图标回退。检查覆盖 32、96、256、512 像素、中文路径、缓存命中、同名文件更新和单文件强制刷新。还会为测试戒指加入一颗远离主体的宝石，模拟旧缓存，再把它标为游离物件，重建后按六种尺寸对比干净戒指的缓存图。每次只在 `verification` 的新目录中操作合成副本。

```powershell
pwsh -File .\tests\verify-shell.ps1
pwsh -File .\tests\verify-cache.ps1
```

第二个脚本使用随机临时扩展名测试注销后的清理，核对六种尺寸的旧图均失效，并确认缓存的 PNG 和原模型保持不变。

在安装目录中执行 `.\VgThumbnail.exe --diagnose | Out-String` 可查看检测报告。改用 `--diagnose-full` 可以主动运行全部取图对照测试。在管理员 PowerShell 中使用 `.\VgThumbnail.exe --repair | Out-String` 会先修复系统注册和组件，再运行检测。两条命令都不会自动更改系统的“仅显示图标”选项。

| 退出码 | 含义 |
| --- | --- |
| 0 | 内置模型渲染和 Windows 取图均成功 |
| 3 | 命令执行失败，例如发现其他程序后来设置的处理程序 |
| 5 | 缺少管理员权限或访问被拒绝 |
| 11 / 12 | 本地渲染失败 / 系统策略限制 |
| 13 / 14 | 注册不完整 / 仅显示图标 |
| 15 / 16 | Windows 取图失败 / 检测未完成 |
| 17 / 18 | 旧版用户注册仍在生效范围内 / Windows 缩略图缓存 COM 不可用 |
| 19 / 20 | 插件 COM 类未注册 / 插件与缓存均能加载但 Windows 取图仍报类未注册 |
| 21 / 22 | 可直接写入缓存 / 可改用独立进程预生成 |
| 23 / 24 | 实际 JCD 关联不匹配 / Windows 图像接口或对照测试异常 |

Windows 扩展实现了 [IThumbnailProvider](https://learn.microsoft.com/en-us/windows/win32/api/thumbcache/nf-thumbcache-ithumbnailprovider-getthumbnail) 和 `IInitializeWithStream`，保留 [Windows 的默认进程隔离和缓存机制](https://learn.microsoft.com/en-us/windows/win32/shell/thumbnail-providers)。安装时向 `HKLM\Software\Classes` 写入系统级缩略图注册项。恢复关联前会检查当前处理器归属，保留其他工具后来设置的关联。

## 开源许可

VgThumbnail 采用 [Apache License 2.0](LICENSE) 开源。安装目录中的 `VgThumbnail-LICENSE.txt` 包含协议全文。第三方组件保留各自的许可证，详见[第三方组件说明](THIRD-PARTY-NOTICES.txt)和安装目录中的 `VgThumbnail-notices.txt`。

[Logo 素材说明](assets/README.md)
