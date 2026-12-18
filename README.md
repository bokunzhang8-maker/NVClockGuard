<p align="center">
  <img src="assets/icon-256.png" width="96" height="96" alt="NVClockGuard Icon" />
</p>

<h1 align="center">NVClockGuard</h1>

<p align="center">
  <strong>Lightweight, Zero-Dependency Windows GUI &amp; Auto-Lock Utility for NVIDIA GPU Clocks</strong><br/>
  轻量级、零依赖的 NVIDIA 独显锁频与开机/唤醒自动保护工具（支持所有 N 卡笔记本与台式机）
</p>

---

## 为什么做这个工具？ / Why NVClockGuard?

许多游戏本或独显设备在长期高负载运行后，可能出现**高电压/高功耗峰值瞬时掉压、高温降频或 PCIe 链路掉卡**（典型表现为玩 3D 游戏时黑屏闪退、`DXGI_ERROR_DEVICE_REMOVED`、`LiveKernelEvent 0x141`、`WHEA-Logger 17`、`nvlddmkm` 掉总线，甚至蓝屏 `0x113`）。

在显卡中低频低压区间完全稳定的情况下，通过官方 `nvidia-smi -lgc` 限制核心最高频率上限，可以大幅降低瞬时功耗与发热量，让设备恢复稳定运行。但 `nvidia-smi -lgc` 在**重启电脑或睡眠唤醒后会失效**，每次手动开管理员命令行非常麻烦。

**NVClockGuard** 将它做成了开箱即用的 3 合 1 桌面小工具：

- **自动识别任意 NVIDIA 显卡**：自动读取显卡型号、最高支持频率与默认 TDP，智能生成 4 档常用甜点频率，并支持 15 MHz 步进微调与滑块拖动。
- **开机 / 登录 / 睡眠唤醒全自动锁频**：通过 Windows 原生计划任务（`SYSTEM` 权限，支持插电与电池、Modern Standby 唤醒）静默执行，内置驱动加载重试机制，不弹黑框。
- **零侵入、不动 CPU 睿频**：仅限制 NVIDIA 独立显卡核心频率上限，完全不影响 CPU 多核睿频与科学计算/仿真软件性能。
- **三合一便捷切换**：
  1. **开启开机自动锁频并立即生效**
  2. **临时恢复默认满血（仅本次开机，下次重启/唤醒自动恢复保护）**
  3. **取消开机自启并恢复默认满血**
- **极致轻巧 & 零外部依赖**：纯原生 C# (.NET Framework 4.x WinForms + GDI+) 编写，编译后单文件约 **125 KB**（含多尺寸高清图标），无需安装运行库。

---

## 系统要求 / Requirements

- Windows 10 / Windows 11（64 位）
- NVIDIA 独立显卡与官方驱动（需自带 `C:\Windows\System32\nvidia-smi.exe`）
- 运行 GUI 需管理员权限（修改 GPU 频率与注册计划任务需要 UAC 授权）

---

## 快速使用 / Quick Start

1. 从 [Releases](../../releases) 下载 `NVClockGuard.exe` 并放到一个固定目录（**不要放在临时目录，开启开机自启后请勿随意移动位置**）。
2. 双击运行 `NVClockGuard.exe`（在 UAC 弹窗点击“是”）。
3. 拖动滑块或点击预设档位选择目标频率上限（推荐先从 **50% 推荐档** 实测稳定性）。
4. 点击绿色主按钮 **「开启开机自动锁频 并立即生效」** 即可。

### 命令行参数（高级用法 / CLI Mode）

```powershell
# 静默锁频至 210–1560 MHz（含 8 次开机驱动等待重试，并写入 nvclockguard.log）
NVClockGuard.exe --apply 1560

# 静默恢复默认满血频率
NVClockGuard.exe --reset
```

---

## 从源码编译 / Build from Source

无需安装 Visual Studio，Windows 自带 `.NET Framework 4.x` 编译器即可一键编译：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

编译成功后将在项目根目录生成 `NVClockGuard.exe`。如需重新生成图标，运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\make-icon.ps1
```

---

## 免责声明 / Disclaimer

本工具仅调用 NVIDIA 官方驱动自带的 `nvidia-smi -lgc` / `-rgc` 接口降低显卡核心最高频率上限，不涉及超频、加压或修改 VBIOS。所有设置均可随时点击“恢复默认满血”或重启后卸载任务完全还原。如硬件存在严重物理损坏，请优先考虑官方保修或专业维修。

## License

[MIT License](LICENSE)
