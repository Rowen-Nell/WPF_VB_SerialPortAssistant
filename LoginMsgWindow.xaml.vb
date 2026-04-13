Imports System.Windows.Media ' 必须引入这个，才能在后台使用颜色代码

Public Class loginMsgWindow

    ' 增加了一个 isSuccess 参数（布尔值：True代表成功，False代表失败）
    Public Sub New(message As String, isSuccess As Boolean)
        InitializeComponent()

        ' 1. 设置界面上的提示文字
        txtMessage.Text = message

        ' 2. 根据成功或失败，动态变身！
        If isSuccess Then
            ' 状态：成功
            ' 图标设为勾勾 (在 VB 后台写 Unicode 字符用 ChrW)
            iconText.Text = ChrW(&HE73E)
            ' 颜色设为绿色
            iconText.Foreground = New SolidColorBrush(ColorConverter.ConvertFromString("#107C10"))
        Else
            ' 状态：失败
            ' 图标设为叉叉 (&#xE711; 是错误图标)
            iconText.Text = ChrW(&HE711)
            ' 颜色设为红色
            iconText.Foreground = New SolidColorBrush(ColorConverter.ConvertFromString("#D13438"))
        End If
    End Sub

    ' 确定按钮点击事件，关闭弹窗
    Private Sub btnOk_Click(sender As Object, e As RoutedEventArgs)
        Me.DialogResult = True
        Me.Close()
    End Sub

End Class