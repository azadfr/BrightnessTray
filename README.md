# BrightnessTray

Windows 10 屏幕亮度调节器。单击任务栏右下角的太阳图标，拖动一条横向滑杆就能调节亮度。点到面板外或按 Esc 收起，保留当前亮度。

面向 **Windows 10 22H2 x64**，使用 C#、WinForms 和 .NET Framework 4.8。程序只在通知区域运行，图标内嵌，普通用户权限即可启动。无需登录、联网或安装额外的 NuGet 包，不会写入开机启动项。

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
| 单击滑轨、按住滑块拖动 | 向右调亮，向左调暗。松手后按硬件实际值校准 |
| 方向键、Page Up / Page Down | 在面板有焦点时调整 1 或 10 个百分点。Home / End 跳至最低或最高档 |
| 按 Esc、点击面板外 | 收起面板，保留已设置的亮度 |
| 右键 → 选择显示器 | 多屏时选择要控制的屏幕。一次只改一台，当前选择保留到本次运行结束 |
| 右键 → 重新检测显示器 | 刷新屏幕列表和亮度状态 |
| 右键 → 退出 | 退出进程，移除托盘图标，保持屏幕当前亮度 |

若要移除程序，先从托盘退出，再删除 EXE。

## 屏幕兼容性

- **笔记本内屏**通过 WMI 读写。硬件若只有离散档位，滑杆会在松手后停到实际支持的值。若无法调节，先确认 Windows 自带的亮度调节和显示驱动是否正常。
- **外接显示器**使用 Windows 的 DDC/CI 高层亮度接口。若提示不可用，请用显示器实体按键进入设置菜单检查 DDC/CI，开启后重新检测。部分扩展坞、转接器、连接方式或显示器模式可能限制控制，可尝试直连。显示器标注支持 DDC/CI 也不保证支持该亮度接口。
- **多屏**默认优先选可调的主屏，其次选第一台可调屏幕。若处于复制模式且无法区分外接屏，请先切换为扩展模式。热插拔或唤醒后程序会重新检测，打开面板时请留意目标名称。
- **调节失败**会重新读取亮度。无法确认实际值时会提供提示和重试按钮。程序不使用黑色遮罩、伽马调节或第三方驱动。

## 开发和测试

[应用项目](BrightnessTray.csproj) 使用 .NET Framework 4.8 和 x64。若已安装 Visual Studio 的 .NET 桌面开发工具和对应目标包，可以在仓库根目录的开发者命令提示符中执行以下命令。

```bat
msbuild tests\BrightnessTray.Tests.csproj /t:Rebuild /p:Configuration=Release /p:Platform=x64
tests\bin\Release\BrightnessTray.Tests.exe
```

应用输出到 `bin\Release\BrightnessTray.exe`。测试项目通过项目引用先编译应用。测试使用模拟显示器，不调用物理屏幕的亮度接口。

| 路径 | 内容 |
| --- | --- |
| [src/Program.cs](src/Program.cs) | 单实例、托盘菜单、系统事件和退出清理 |
| [src/Flyout.cs](src/Flyout.cs) · [src/BrightnessSlider.cs](src/BrightnessSlider.cs) · [src/Palette.cs](src/Palette.cs) | 弹出面板、滑杆、系统颜色和缩放 |
| [src/Brightness.cs](src/Brightness.cs) · [src/DisplayWorker.cs](src/DisplayWorker.cs) · [src/Devices.cs](src/Devices.cs) | 档位换算、设备选择、后台请求合并和写后核对 |
| [src/WmiDevice.cs](src/WmiDevice.cs) · [src/DdcDevice.cs](src/DdcDevice.cs) · [src/NativeDisplays.cs](src/NativeDisplays.cs) | WMI、外接屏识别、Windows 显示器配置接口和句柄释放 |
| [tests/Tests.cs](tests/Tests.cs) | 11 组自动测试，覆盖数值边界、设备错误、过期回调、图标与窗体等 |
| [assets](assets) · [tools/make-icons.js](tools/make-icons.js) | 已生成的多尺寸 ICO 及可选的重绘脚本。只在需要修改图标时运行 `node tools/make-icons.js` |

## Windows 实机验收

自动测试不依赖物理显示器。以下项目应在目标电脑上另外验证，测试前记下原亮度，结束后恢复。

- [ ] 启动、打开面板、重新检测都不会自动改变亮度。重复启动仅有一个图标。
- [ ] 深色、浅色任务栏和 100%、125%、150%、200% 缩放下图标清晰。任务栏移到侧边后窗口仍在可见区域。
- [ ] 从 30% 快速拖到 80% 再回到 45%，不回跳。用键盘亮度键或显示器按键改变亮度，再次打开能看到新值。
- [ ] 双屏分别选中测试，另一屏亮度不变。拔线、重新连接、休眠唤醒或资源管理器重启后仍可使用。
- [ ] 关闭外接屏 DDC/CI 后显示提示，恢复后可重新检测。退出后任务管理器中不再有 BrightnessTray 进程。
