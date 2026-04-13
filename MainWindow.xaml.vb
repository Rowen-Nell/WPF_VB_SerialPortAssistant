Imports System.IO.Ports
Imports System.Management
Imports System.Text.RegularExpressions
Imports System.Windows.Threading

Public Class MainWindow

#Region "1. 全局变量与引擎声明"
    ' =========================================================================
    ' 核心全局对象与状态位声明
    ' =========================================================================

    ' 物理串口对象，启用 WithEvents 以支持底层中断事件的异步捕获
    Private WithEvents serialPort As New SerialPort()

    ' UI 锁标志位：用于在窗体初始化渲染期间，屏蔽控件的默认触发事件，防止空指针
    Private isInitializing As Boolean = True

    ' =========================================================================
    ' 核心断帧引擎 (50ms 滑动窗口算法)
    ' =========================================================================
    Private rxBuffer As New List(Of Byte)() ' 用于暂存串口碎片的“数据水桶”
    Private rxSyncLock As New Object()      ' 线程安全锁，防止 UI 线程和串口中断线程抢夺数据
    Private WithEvents frameTimer As New System.Timers.Timer(50) ' 50毫秒超时定时器（断帧判定）
#End Region

#Region "2. 生命周期与硬件枚举 (WMI)"
    ''' <summary>
    ''' 主窗体加载事件：负责执行启动时的硬件设备自检与 UI 状态复位
    ''' </summary>
    Private Sub MainWindow_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        ScanComPorts()
        frameTimer.AutoReset = False ' 定时器只触发一次，避免重复刷屏
        isInitializing = False
    End Sub

    ''' <summary>
    ''' 硬件设备枚举引擎：调用 Windows WMI 接口获取所有活动的串行外设，并执行纯数字自然排序
    ''' </summary>
    Private Sub ScanComPorts()
        cmbPorts.Items.Clear()
        Dim tempPortList As New List(Of HardwarePortInfo)()

        Try
            ' 实例化 WMI 查询对象，过滤系统即插即用设备(PnP)中包含 "(COM" 字样的硬件
            Dim searcher As New ManagementObjectSearcher("root\CIMV2", "SELECT * FROM Win32_PnPEntity WHERE Caption LIKE '%(COM%'")

            For Each queryObj As ManagementObject In searcher.Get()
                If queryObj("Caption") IsNot Nothing Then
                    Dim caption As String = queryObj("Caption").ToString()

                    ' 使用正则表达式精准提取物理端口号 (如 COM12)
                    Dim match As Match = Regex.Match(caption, "\((COM\d+)\)")
                    If match.Success Then
                        Dim pName As String = match.Groups(1).Value
                        Dim pDesc As String = caption.Replace(match.Value, "").Trim()

                        tempPortList.Add(New HardwarePortInfo() With {
                            .PortName = pName,
                            .DisplayText = pName.PadRight(10) & pDesc
                        })
                    End If
                End If
            Next
        Catch ex As Exception
            ' 降级处理：若系统环境禁用 WMI 权限，则回退使用 .NET 标准系统 API
            For Each p In SerialPort.GetPortNames()
                tempPortList.Add(New HardwarePortInfo() With {
                    .PortName = p,
                    .DisplayText = p & "  (标准串行端口)"
                })
            Next
        End Try

        ' 端口集合渲染与排序逻辑
        If tempPortList.Count > 0 Then
            ' 基于 LINQ 执行纯数字升序排列，解决字符串排序导致 "COM10" 排在 "COM2" 前面的Bug
            Dim sortedPorts = tempPortList.OrderBy(Function(info) CInt(info.PortName.Replace("COM", ""))).ToList()

            For Each item In sortedPorts
                cmbPorts.Items.Add(item)
            Next
            cmbPorts.SelectedIndex = 0
        Else
            cmbPorts.Items.Add("未检测到设备")
            cmbPorts.SelectedIndex = 0
        End If
    End Sub

    ''' <summary>
    ''' 智能动态侦测：当用户下拉端口列表时，实时刷新硬件总线状态
    ''' </summary>
    Private Sub cmbPorts_DropDownOpened(sender As Object, e As EventArgs) Handles cmbPorts.DropDownOpened
        If serialPort IsNot Nothing AndAlso Not serialPort.IsOpen Then
            ScanComPorts()
        End If
    End Sub
#End Region

#Region "3. 物理串口开闭与参数装载"
    ''' <summary>
    ''' 开启外设通信链路，下发通信协议参数
    ''' </summary>
    Private Sub btnOpenPort_Click(sender As Object, e As RoutedEventArgs)
        Try
            ' 拦截非法挂载请求
            If cmbPorts.SelectedItem Is Nothing OrElse cmbPorts.Items.Count = 0 OrElse cmbPorts.SelectedItem.ToString() = "未检测到设备" Then
                MessageBox.Show("未检测到有效的硬件挂载点，请检查物理连接。", "硬件未就绪", MessageBoxButton.OK, MessageBoxImage.Warning)
                Return
            End If

            ' 解析目标句柄名称
            Dim portName As String = If(TypeOf cmbPorts.SelectedItem Is HardwarePortInfo,
                                        CType(cmbPorts.SelectedItem, HardwarePortInfo).PortName,
                                        cmbPorts.SelectedItem.ToString())

            ' 装配底层通信寄存器参数
            serialPort.PortName = portName
            serialPort.BaudRate = CInt(cmbBaudRate.Text)
            serialPort.DataBits = CInt(CType(cmbDataBits.SelectedItem, ComboBoxItem).Content)

            ' 停止位映射
            Select Case CType(cmbStopBits.SelectedItem, ComboBoxItem).Content.ToString()
                Case "0" : serialPort.StopBits = StopBits.None
                Case "1" : serialPort.StopBits = StopBits.One
                Case "1.5" : serialPort.StopBits = StopBits.OnePointFive
                Case "2" : serialPort.StopBits = StopBits.Two
            End Select

            ' 校验位映射
            Dim parityStr As String = CType(cmbParity.SelectedItem, ComboBoxItem).Content.ToString()
            If parityStr.Contains("None") Then serialPort.Parity = Parity.None
            If parityStr.Contains("Odd") Then serialPort.Parity = Parity.Odd
            If parityStr.Contains("Even") Then serialPort.Parity = Parity.Even
            If parityStr.Contains("Mark") Then serialPort.Parity = Parity.Mark
            If parityStr.Contains("Space") Then serialPort.Parity = Parity.Space

            ' 开启物理层句柄，挂载异步接收中断
            serialPort.Open()
            AddHandler serialPort.DataReceived, AddressOf serialPort_DataReceived

            ' 锁定 UI，保障运行期参数不可篡改
            btnOpenPort.IsEnabled = False
            btnClosePort.IsEnabled = True
            cmbPorts.IsEnabled = False
            cmbBaudRate.IsEnabled = False
            cmbDataBits.IsEnabled = False
            cmbStopBits.IsEnabled = False
            cmbParity.IsEnabled = False

        Catch ex As UnauthorizedAccessException
            MessageBox.Show("访问被拒绝：该外设已被其他进程（如烧录工具）独占。", "资源冲突", MessageBoxButton.OK, MessageBoxImage.Error)
        Catch ex As Exception
            MessageBox.Show("底层总线初始化失败：" & vbCrLf & ex.Message, "系统异常", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    ''' <summary>
    ''' 释放外设通信链路，回收系统资源
    ''' </summary>
    Private Sub btnClosePort_Click(sender As Object, e As RoutedEventArgs)
        Try
            If serialPort.IsOpen Then
                ' 极其重要：必须先卸载中断事件，再关闭串口，防止句柄释放后触发内存溢出
                RemoveHandler serialPort.DataReceived, AddressOf serialPort_DataReceived
                serialPort.Close()
            End If

            ' 释放 UI 锁
            btnOpenPort.IsEnabled = True
            btnClosePort.IsEnabled = False
            cmbPorts.IsEnabled = True
            cmbBaudRate.IsEnabled = True
            cmbDataBits.IsEnabled = True
            cmbStopBits.IsEnabled = True
            cmbParity.IsEnabled = True

        Catch ex As Exception
            MessageBox.Show("资源释放过程发生异常：" & ex.Message, "系统错误", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub
#End Region

#Region "4. 气泡渲染与日志系统"
    ''' <summary>
    ''' 前端 UI 渲染引擎：将清洗后的数据组装为独立气泡并推送到 ListBox
    ''' </summary>
    Private Sub AddChatBubble(msg As String, isTx As Boolean, mode As String)
        ' 剥离隐形控制字符，防止气泡被多余的回车换行撑大
        Dim cleanMsg As String = msg.TrimEnd(vbCr, vbLf)

        ' 构造极简的数据对象（颜色完全交由 XAML 前端的 DataTrigger 处理，实现前后端分离）
        Dim bubble As New ChatMessage() With {
            .MessageText = cleanMsg,
            .TimeAndFormat = DateTime.Now.ToString("HH:mm:ss.fff") & "  [" & mode & "]",
            .Align = If(isTx, HorizontalAlignment.Right, HorizontalAlignment.Left)
        }

        lstChat.Items.Add(bubble)

        ' 智能滚动判定
        If tglPauseRecv.IsChecked = False Then
            lstChat.ScrollIntoView(bubble)
        End If
    End Sub

    ''' <summary>
    ''' 日志操作：清空屏幕
    ''' </summary>
    Private Sub btnClearRecv_Click(sender As Object, e As RoutedEventArgs)
        If lstChat IsNot Nothing Then lstChat.Items.Clear()
    End Sub

    ''' <summary>
    ''' 日志操作：转储极其工整的分析师级文本报告
    ''' </summary>
    Private Sub btnSaveLog_Click(sender As Object, e As RoutedEventArgs)
        If lstChat Is Nothing OrElse lstChat.Items.Count = 0 Then
            MessageBox.Show("当前气泡列表为空，无需写入。", "操作中止", MessageBoxButton.OK, MessageBoxImage.Information)
            Return
        End If

        Dim sfd As New Microsoft.Win32.SaveFileDialog() With {
            .Filter = "文本文件 (*.txt)|*.txt",
            .Title = "转储通信日志",
            .FileName = "SerialLog_" & DateTime.Now.ToString("yyyyMMdd_HHmmss") & ".txt"
        }

        If sfd.ShowDialog() = True Then
            Try
                Dim logBuilder As New System.Text.StringBuilder()
                For Each item As ChatMessage In lstChat.Items
                    Dim direction As String = If(item.Align = HorizontalAlignment.Right, "[Tx 发送] =>", "<= [Rx 接收]")
                    logBuilder.AppendLine(item.TimeAndFormat & "  " & direction)
                    logBuilder.AppendLine(item.MessageText)
                    logBuilder.AppendLine(New String("-"c, 50))
                Next
                System.IO.File.WriteAllText(sfd.FileName, logBuilder.ToString())
                MessageBox.Show("数据流转储成功！", "写入成功")
            Catch ex As Exception
                MessageBox.Show("I/O 写入异常: " & ex.Message, "系统错误", MessageBoxButton.OK, MessageBoxImage.Error)
            End Try
        End If
    End Sub
#End Region

#Region "5. 数据链路收发与 50ms 断帧引擎"
    ''' <summary>
    ''' 数据下发引擎：装配校验码、格式化并推入物理层总线
    ''' </summary>
    Private Sub btnSend_Click(sender As Object, e As RoutedEventArgs)
        If serialPort Is Nothing OrElse Not serialPort.IsOpen Then
            MessageBox.Show("通信链路未建立，请先打开串口。", "状态非法", MessageBoxButton.OK, MessageBoxImage.Warning)
            Return
        End If

        Dim sendText As String = txtSend.Text
        If String.IsNullOrEmpty(sendText) Then Return

        Try
            Dim buffer() As Byte
            Dim currentMode As String = If(rdoSendHex.IsChecked = True, "HEX", "ASCII")

            If currentMode = "HEX" Then
                buffer = HexStringToByteArray(sendText)

                ' 动态追加工业校验码
                If cmbCheckSum IsNot Nothing AndAlso cmbCheckSum.SelectedIndex > 0 Then
                    Dim originalLen As Integer = buffer.Length
                    Select Case cmbCheckSum.SelectedIndex
                        Case 1 ' CS 校验和
                            Array.Resize(buffer, originalLen + 1)
                            buffer(originalLen) = GetCheckSum(buffer.Take(originalLen).ToArray())
                        Case 2 ' BCC 异或
                            Array.Resize(buffer, originalLen + 1)
                            buffer(originalLen) = GetBCC(buffer.Take(originalLen).ToArray())
                        Case 3 ' Modbus CRC-16
                            Dim crc = GetModbusCrc16(buffer.Take(originalLen).ToArray())
                            Array.Resize(buffer, originalLen + 2)
                            buffer(originalLen) = crc(0)
                            buffer(originalLen + 1) = crc(1)
                    End Select
                End If

                ' 发送后立刻在界面绘制发送方(Tx)气泡
                AddChatBubble(BitConverter.ToString(buffer).Replace("-", " "), True, currentMode)
            Else
                buffer = System.Text.Encoding.Default.GetBytes(sendText)
                AddChatBubble(sendText, True, currentMode)
            End If

            ' 压入底层驱动并清空发送框
            serialPort.Write(buffer, 0, buffer.Length)
            txtSend.Clear()

        Catch ex As Exception
            MessageBox.Show("数据发送失败：" & vbCrLf & ex.Message, "I/O 异常", MessageBoxButton.OK, MessageBoxImage.Error)
        End Try
    End Sub

    ''' <summary>
    ''' 异步接收中断回调：负责高效“接水”，严禁在此处直接操作 UI
    ''' </summary>
    Private Sub serialPort_DataReceived(sender As Object, e As SerialDataReceivedEventArgs)
        Try
            Dim bytesToRead As Integer = serialPort.BytesToRead
            If bytesToRead = 0 Then Return

            Dim buf(bytesToRead - 1) As Byte
            serialPort.Read(buf, 0, bytesToRead)

            ' 线程安全：将碎片数据压入全局水桶
            SyncLock rxSyncLock
                rxBuffer.AddRange(buf)
                ' 核心：每收到一个字节，立刻刷新 50ms 超时定时器！
                frameTimer.Stop()
                frameTimer.Start()
            End SyncLock
        Catch ex As Exception
            ' 中断线程静默吞异常，防止程序崩溃
        End Try
    End Sub

    ''' <summary>
    ''' 断帧触发器：50毫秒总线静默后，判定一帧数据结束，开始跨线程渲染
    ''' </summary>
    Private Sub frameTimer_Elapsed(sender As Object, e As Timers.ElapsedEventArgs) Handles frameTimer.Elapsed
        Dim data As Byte()

        ' 线程安全：一口气倒出水桶里的完整一句话，并清空水桶备用
        SyncLock rxSyncLock
            If rxBuffer.Count = 0 Then Return
            data = rxBuffer.ToArray()
            rxBuffer.Clear()
        End SyncLock

        ' 跨线程委托：将数据丢给 WPF 的主 UI 线程去画气泡
        Dispatcher.Invoke(Sub()
                              Dim currentMode As String = If(rdoRecvHex.IsChecked = True, "HEX", "ASCII")
                              Dim receivedText As String = ""

                              If currentMode = "HEX" Then
                                  receivedText = BitConverter.ToString(data).Replace("-", " ")
                              Else
                                  receivedText = System.Text.Encoding.Default.GetString(data)
                              End If

                              ' 绘制接收方(Rx)气泡
                              AddChatBubble(receivedText, False, currentMode)
                          End Sub)
    End Sub
#End Region

#Region "6. 格式化与校验算法核心库"
    ''' <summary>
    ''' 字符串清洗与 HEX 字节数组反序列化
    ''' </summary>
    Private Function HexStringToByteArray(hex As String) As Byte()
        hex = hex.Replace(" ", "").Replace(vbCr, "").Replace(vbLf, "")
        If hex.Length Mod 2 <> 0 Then hex = "0" & hex ' 字节对齐处理，防止奇数位溢出崩溃
        Dim bytes(hex.Length \ 2 - 1) As Byte
        For i As Integer = 0 To hex.Length - 1 Step 2
            bytes(i \ 2) = Convert.ToByte(hex.Substring(i, 2), 16)
        Next
        Return bytes
    End Function

    Private Function AsciiToHex(asciiStr As String) As String
        If String.IsNullOrEmpty(asciiStr) Then Return ""
        Dim bytes As Byte() = System.Text.Encoding.Default.GetBytes(asciiStr)
        Return BitConverter.ToString(bytes).Replace("-", " ")
    End Function

    Private Function HexToAscii(hexStr As String) As String
        If String.IsNullOrEmpty(hexStr) Then Return ""
        Try
            Dim bytes As Byte() = HexStringToByteArray(hexStr)
            Return System.Text.Encoding.Default.GetString(bytes)
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' 工业级算法：CRC-16 (Modbus 标准多项式 0xA001)
    ''' </summary>
    Private Function GetModbusCrc16(data As Byte()) As Byte()
        Dim crc As UShort = &HFFFF
        For i As Integer = 0 To data.Length - 1
            crc = crc Xor data(i)
            For j As Integer = 0 To 7
                If (crc And 1) = 1 Then
                    crc = (crc >> 1) Xor &HA001
                Else
                    crc = crc >> 1
                End If
            Next
        Next
        Return New Byte() {CByte(crc And &HFF), CByte((crc >> 8) And &HFF)}
    End Function

    ''' <summary>
    ''' 基础校验算法：算术和校验 (CheckSum, 模256)
    ''' </summary>
    Private Function GetCheckSum(data As Byte()) As Byte
        Dim sum As Integer = 0
        For Each b As Byte In data
            sum += b
        Next
        Return CByte(sum Mod 256)
    End Function

    ''' <summary>
    ''' 基础校验算法：异或/块校验字符 (BCC/XOR)
    ''' </summary>
    Private Function GetBCC(data As Byte()) As Byte
        Dim bcc As Byte = 0
        For Each b In data
            bcc = bcc Xor b
        Next
        Return bcc
    End Function
#End Region

#Region "7. 界面辅助与输入防呆处理"
    ' HEX / ASCII 实时互转逻辑
    Private Sub rdoSendHex_Checked(sender As Object, e As RoutedEventArgs) Handles rdoSendHex.Checked
        If isInitializing OrElse txtSend Is Nothing Then Return
        txtSend.Text = AsciiToHex(txtSend.Text)
        If cmbCheckSum IsNot Nothing Then cmbCheckSum.IsEnabled = True
    End Sub

    Private Sub rdoSendAscii_Checked(sender As Object, e As RoutedEventArgs) Handles rdoSendAscii.Checked
        If isInitializing OrElse txtSend Is Nothing Then Return
        txtSend.Text = HexToAscii(txtSend.Text)
        If cmbCheckSum IsNot Nothing Then
            cmbCheckSum.SelectedIndex = 0
            cmbCheckSum.IsEnabled = False
        End If
    End Sub

    ''' <summary>
    ''' HEX 模式输入框防呆与格式标准化 (二次点击单选框执行脏数据清洗)
    ''' </summary>
    Private Sub rdoSendHex_Click(sender As Object, e As RoutedEventArgs) Handles rdoSendHex.Click
        If isInitializing OrElse txtSend Is Nothing Then Return
        Dim rawText As String = txtSend.Text.Replace(" ", "").Replace(vbCr, "").Replace(vbLf, "")
        If String.IsNullOrEmpty(rawText) Then Return

        Dim formatted As String = ""
        For i As Integer = 0 To rawText.Length - 1 Step 2
            If i + 1 < rawText.Length Then
                formatted &= rawText.Substring(i, 2) & " "
            Else
                formatted &= "0" & rawText.Substring(i, 1) & " " ' 尾部奇数字节自动补零前导
            End If
        Next
        txtSend.Text = formatted.Trim()
        txtSend.SelectionStart = txtSend.Text.Length ' 光标归位
    End Sub
#End Region

#Region "8. 内部数据结构模型"
    ''' <summary>
    ''' 纯净版聊天气泡数据模型 (移除了色彩控制，全面拥抱 XAML DataTrigger)
    ''' </summary>
    Public Class ChatMessage
        Public Property MessageText As String
        Public Property TimeAndFormat As String
        Public Property Align As HorizontalAlignment
    End Class

    ''' <summary>
    ''' 硬件句柄信息封装类，用于在 UI 层与物理通信层之间传递格式化数据
    ''' </summary>
    Private Class HardwarePortInfo
        Public Property PortName As String
        Public Property DisplayText As String

        Public Overrides Function ToString() As String
            Return DisplayText
        End Function
    End Class
#End Region

End Class