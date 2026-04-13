Class LoginMainWindow

    ' 登录按钮点击事件
    Private Sub btnLogin_Click(sender As Object, e As RoutedEventArgs)
        Dim inputUsername As String = txtUsername.Text
        Dim inputPassword As String = txtPassword.Password

        If inputUsername = "admin" AndAlso inputPassword = "123456" Then

            ' 1. 召唤改名后的提示窗 (传入 True 显示绿勾)
            Dim msgBox As New loginMsgWindow("登录成功，正在进入系统...", True)
            msgBox.Owner = Me

            ' 2. 只有当用户点击了弹窗的“确定”(返回 True) 后，才执行放行
            If msgBox.ShowDialog() = True Then
                ' 🌟 核心串联代码 🌟
                ' 实例化串口主程序
                Dim mainApp As New MainWindow()
                ' 显示串口主程序
                mainApp.Show()
                ' 彻底关闭当前的登录大门
                Me.Close()
            End If

        Else

            ' 召唤改名后的提示窗 (传入 False 显示红叉)
            Dim msgBox As New loginMsgWindow("用户名或密码错误，请重新输入！", False)
            msgBox.Owner = Me
            msgBox.ShowDialog()

            txtPassword.Clear()
            txtPassword.Focus()

        End If
    End Sub

    ' 取消按钮
    Private Sub btnCancel_Click(sender As Object, e As RoutedEventArgs)
        txtUsername.Text = String.Empty
        txtPassword.Password = String.Empty
        txtUsername.Focus()
    End Sub

End Class