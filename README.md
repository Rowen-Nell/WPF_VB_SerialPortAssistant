# 串口调试助手 (Serial Port Assistant)

![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)
![Platform: Windows](https://img.shields.io/badge/Platform-Windows-lightgray.svg)
![Framework: WPF](https://img.shields.io/badge/Framework-WPF-purple.svg)
![Language: VB.NET](https://img.shields.io/badge/Language-VB.NET-blue.svg)

本项目是一个基于 **WPF** 与 **VB.NET** 开发的串口通信调试工具。采用气泡式视图，将 发送 与 接收 数据流进行结构化分离，旨在提高硬件调试与上位机开发过程中的数据可读性与分析效率。

## 📸 界面预览

| ![主界面_浅色](./Images/Screenshot01.png) | ![主界面_深色](./Images/Screenshot02.png) |
| --------------------------------------------- | --------------------------------------------- |

------

## 核心特性

- **气泡式数据视图**：采用数据流布局模式，视觉隔离发送与接收数据，支持界面渲染状态控制（自动滚动/暂停滚动）。
- **自适应断帧机制**：底层基于线程安全的滑动窗口算法，设定 50ms 总线静默期作为数据断帧判定标准，解决异步通信中的数据碎片化问题。
- **通信校验算法集成**：支持在十六进制（HEX）发送模式下自动计算并附加工业标准校验码，包含：
  - CheckSum (算术和校验, CS)
  - BCC (异或/块校验)
  - Modbus CRC-16
- **多格式数据处理**：提供 HEX 与 ASCII 编码模式的实时转换，内置 HEX 模式输入数据的自动对齐与格式化校验逻辑。
- **结构化日志导出**：支持将当前通信会话导出为标准化文本文件，并自动附加毫秒级时间戳与收发标识。

## 系统要求

- **操作系统**：Windows 10 / 11
- **开发工具**：Visual Studio 2026
- **运行环境**：.NET Desktop Runtime 10.0