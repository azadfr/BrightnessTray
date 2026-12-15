# BrightnessTray 1.1.0

Windows 10 屏幕亮度调节器。把鼠标放在右下角的太阳图标上，直接滚动滚轮就能调亮或调暗。也可以单击图标打开面板，滚动或拖动滑杆。点到面板外或按 Esc 收起。

面向 **Windows 10 22H2 x64**，使用 C#、WinForms 和 .NET Framework 4.8。图标内嵌，可离线运行，默认不注册开机启动。无需管理员权限或额外的 NuGet 包。

## 从 1.0.0 升级

解压源码包，用下方任一方法生成新版 EXE。已有仓库可以在原位置覆盖项目内容并提交，务必带上新增的源文件和更新后的项目文件。右键旧版太阳图标，选择「退出」，再用新版替换原来的 EXE。若旧进程还在运行，单实例保护会让新版直接退出。

**修复内屏误报。** 旧版要求 WMI 调用返回明确的数字状态，而且在调用抛出异常时跳过延迟复查。即使屏幕已经达到目标，旧版仍可能显示「调节失败」。新版在松手或滚动后核对实际亮度，首次读数不符时再复查两次。达到目标后正常显示标题，实际未改变或无法读取时保留提示。

## 从源码获取 EXE

### 方法一　用 GitHub Actions 编译

1. **先解压源码包。** 新建 GitHub 仓库，将解压后的项目内容放到仓库根目录。可使用 GitHub Desktop 提交整个项目，或在 GitHub 网页的 **Add file → Upload files** 上传。根目录应直接包含 `BrightnessTray.csproj`、`app.manifest`、`src`、`tests`、`assets` 和 `.github`。
2. 确认仓库里有 [`.github/workflows/build.yml`](.github/workflows/build.yml)。如果网页上传时漏掉点开头的目录，用 **Add file → Create new file**，文件名填 `.github/workflows/build.yml`，粘贴源码包中同名文件的全部内容后提交。只上传 ZIP 或把流程文件放在子目录下不会触发构建。
3. 提交后打开 **Actions → Build Windows**。若仓库禁用了 Actions，先在仓库设置中启用。也可在默认分支上使用 **Run workflow** 手动触发。
4. 打开带绿色对勾的运行记录，滚动到 **Artifacts**，下载 **BrightnessTray-win-x64**。解压，双击 `BrightnessTray.exe`。运行时只需要这个文件。
5. 如构建失败，打开红色步骤，查看第一条编译错误或测试失败信息。流程仅在编译、测试和输出检查全部成功后上传 EXE。

### 方法二　在 Windows 电脑上本地编译

将源码包完整解压到可写目录，在 64 位 Windows 10 上双击 [`build.cmd`](build.cmd)。脚本会调用系统 .NET Framework 目录中的 C# 编译器并运行相同的测试用例。看到 `Ready` 后，运行 `bin\Local\BrightnessTray.exe`。旁边的测试程序可以留在原处。

本地脚本无需管理员权限，不下载软件。如果本机没有该编译器，使用方法一。应用未进行商业代码签名。请只运行来自自己确认过的源码和构建记录的文件。

## 使用方法

第一次运行时，Windows 可能把图标收入隐藏区域。单击任务栏向上的箭头，将太阳拖到音量图标旁即可。重复启动不会增加图标。

| 操作 | 结果 |
| --- | --- |
| 左键单击太阳 | 显示或收起滑杆。打开时重新读取当前亮度 |
| 鼠标悬停在太阳图标或面板上滚动 | 向上调亮、向下调暗，每格 5 个百分点。在图标上滚动无需先单击 |
| 按住 Ctrl 滚动 | 每格微调 1 个百分点。高精度滚轮的小幅滚动会累计 |
| 单击滑轨、按住滑块拖动 | 向右调亮，向左调暗。松手后按硬件实际值校准 |
| 方向键、Page Up / Page Down | 在面板有焦点时调整 1 或 10 个百分点。Home / End 跳至最低或最高档 |
| 按 Esc、点击面板外 | 收起面板，保留已设置的亮度 |
| 右键 → 选择显示器 | 多屏时选择要控制的屏幕。一次只改一台，当前选择保留到本次运行结束 |
| 右键 → 重新检测显示器 | 刷新屏幕列表和亮度状态 |
| 右键 → 开机启动 | 单击勾选，再次单击取消。重新打开菜单即可核对 |
| 右键 → 退出 | 退出进程，移除托盘图标，保持屏幕当前亮度 |

如果硬件只支持固定档位，程序优先选择最接近的档位。滚动一步不足以离开原档位时，会沿滚动方向移动到下一个可用档位。例如，当前亮度为 50%，设备只支持 25%、50% 和 75% 三档，此时向上滚动一格会变成 75%。

托盘图标的滚动由 Windows 鼠标回调处理。只有光标进入太阳图标区域后才临时启用，离开后解除。程序只处理该图标范围内的垂直滚动，不记录鼠标或键盘活动。若系统策略限制了托盘滚动，可打开面板滚动或拖动滑杆。

## 开机启动

请先将 EXE 放在固定目录。勾选后，程序为当前用户注册 Windows 登录启动项，登录后静默进入托盘，不打开面板，也不修改亮度。取消勾选即可移除该项，无需重启程序。

- 注册位置为 `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `BrightnessTray`，内容是带双引号的当前 EXE 完整路径。其他程序的启动项不受影响。
- 将 EXE 移动到新目录后，请运行新位置的程序，选择「开机启动（改用当前路径）」。如果曾在任务管理器中禁用此项，需在 Windows「设置 → 应用 → 启动」中重新允许。程序不会绕过系统禁用设置。
- 卸载时先取消「开机启动」，再右键退出并删除 EXE。

## 屏幕兼容性

- **笔记本内屏**通过 WMI 读写。硬件若只有离散档位，滑杆会在松手后停到实际支持的值。若无法调节，先确认 Windows 自带的亮度调节和显示驱动是否正常。
- **外接显示器**使用 Windows 的 DDC/CI 高层亮度接口。若提示不可用，请用显示器实体按键进入设置菜单检查 DDC/CI，开启后重新检测。部分扩展坞、转接器、连接方式或显示器模式可能限制控制，可尝试直连。显示器标注支持 DDC/CI 也不保证支持该亮度接口。
- **多屏**默认优先选可调的主屏，其次选第一台可调屏幕。若处于复制模式且无法区分外接屏，请先切换为扩展模式。热插拔或唤醒后程序会重新检测，打开面板时请留意目标名称。
- **亮度未改变**时先尝试选择另一个亮度档位。如果无法读取亮度，单击「重试」重新检测。程序不使用黑色遮罩、伽马调节或第三方驱动。

## 开发和测试

[应用项目](BrightnessTray.csproj) 使用 .NET Framework 4.8 和 x64。若已安装 Visual Studio 的 .NET 桌面开发工具和对应目标包，可以在仓库根目录的开发者命令提示符中执行以下命令。

```bat
msbuild tests\BrightnessTray.Tests.csproj /t:Rebuild /p:Configuration=Release /p:Platform=x64
tests\bin\Release\BrightnessTray.Tests.exe
```

应用输出到 `bin\Release\BrightnessTray.exe`。测试项目通过项目引用先编译应用。测试使用模拟显示器，不调用物理屏幕的亮度接口。

| 路径 | 内容 |
| --- | --- |
| [src/Program.cs](src/Program.cs) · [src/StartupRegistration.cs](src/StartupRegistration.cs) | 单实例、托盘菜单、当前用户登录启动和退出清理 |
| [src/TrayIcon.cs](src/TrayIcon.cs) · [src/TrayWheel.cs](src/TrayWheel.cs) · [src/Wheel.cs](src/Wheel.cs) | 托盘图标、滚轮位置判断、连续滚动和档位处理 |
| [src/Flyout.cs](src/Flyout.cs) · [src/BrightnessSlider.cs](src/BrightnessSlider.cs) · [src/Palette.cs](src/Palette.cs) | 弹出面板、滑杆、系统颜色和缩放 |
| [src/Brightness.cs](src/Brightness.cs) · [src/DisplayWorker.cs](src/DisplayWorker.cs) · [src/Devices.cs](src/Devices.cs) | 档位换算、设备选择、后台请求合并和写后核对 |
| [src/WmiDevice.cs](src/WmiDevice.cs) · [src/DdcDevice.cs](src/DdcDevice.cs) · [src/NativeDisplays.cs](src/NativeDisplays.cs) | WMI、外接屏识别、Windows 显示器配置接口和句柄释放 |
| [tests/Tests.cs](tests/Tests.cs) | 16 组自动测试，覆盖误报、延迟回读、滚动合并、开机启动及原有功能。启动项测试使用独立的临时注册表键，结束时清理，不操作真实启动项 |
| [assets](assets) · [tools/make-icons.js](tools/make-icons.js) | 已生成的多尺寸 ICO 及可选的重绘脚本。只在需要修改图标时运行 `node tools/make-icons.js` |

## Windows 实机验收

自动测试不依赖物理显示器。以下项目应在目标电脑上另外验证，测试前记下原亮度，结束后恢复。

- [ ] 启动、打开面板、重新检测都不会自动改变亮度。重复启动仅有一个图标。
- [ ] 用笔记本内屏拖到 83% 或附近支持的档位。亮度已生效且读数一致时，标题仍为「屏幕亮度」。
- [ ] 在太阳图标和弹出面板上分别滚动。以支持逐级调节的屏幕为例，从 50% 上滚一格到 55%，按 Ctrl 下滚一格到 54%。鼠标在音量图标或其他窗口时不改变亮度。
- [ ] 使用键盘亮度键调节后，再悬停托盘图标滚动，确认以更新后的亮度为起点。
- [ ] 勾选「开机启动」后注销再登录，确认程序进入托盘。取消后再次注销登录，确认不自动启动。
- [ ] 深色、浅色任务栏和 100%、125%、150%、200% 缩放下图标清晰。任务栏移到侧边后窗口仍在可见区域。
- [ ] 从 30% 快速拖到 80% 再回到 45%，不回跳。用键盘亮度键或显示器按键改变亮度，再次打开能看到新值。
- [ ] 双屏分别选中测试，另一屏亮度不变。拔线、重新连接、休眠唤醒或资源管理器重启后仍可使用。
- [ ] 关闭外接屏 DDC/CI 后显示提示，恢复后可重新检测。退出后任务管理器中不再有 BrightnessTray 进程。
