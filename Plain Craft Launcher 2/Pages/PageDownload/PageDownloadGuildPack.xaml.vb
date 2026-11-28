' 本分支（PCL2-DLPatched）：公会整合包页面。
' 技术原型：从 CDN 拉取清单，列表展示，一键下载安装。
Partial Public Class PageDownloadGuildPack

    ''' <summary>
    ''' 已加载的整合包列表。
    ''' </summary>
    Private Packs As New List(Of ModPackList.PackEntry)

    Private Sub PageDownloadGuildPack_Loaded(sender As Object, e As RoutedEventArgs) Handles Me.Loaded
        If TextListUrl.Text Is Nothing OrElse TextListUrl.Text.Trim = "" Then
            TextListUrl.Text = ModPackList.GetPackListUrl()
        End If
        '只在首次进入时自动拉取，避免每次切页都重新请求
        If Packs.Count = 0 Then LoadPackList()
    End Sub

    Private Sub BtnRefresh_Click(sender As Object, e As MouseButtonEventArgs)
        '保存本次填写的地址，下次进入沿用
        Dim Url As String = If(TextListUrl.Text, "").Trim()
        If Url <> "" Then Settings.Set("ToolPackListUrl", Url)
        LoadPackList()
    End Sub

    ''' <summary>
    ''' 在工作线程拉取清单，完成后回到 UI 线程渲染。
    ''' </summary>
    Private Sub LoadPackList()
        Dim Url As String = If(TextListUrl.Text, "").Trim()
        If Url = "" Then
            SetState("请先填写整合包清单的地址。", IsError:=True)
            Return
        End If
        SetState("正在加载……")
        '注意：这里不清空已有列表。CDN 偶发超时，若先清空再失败，
        '用户就会面对一个空页面 + 一屏报错，看不到原本能用的那些整合包。
        '只有成功拿到新数据时才替换列表。
        RunInThread(
        Sub()
            Try
                Dim Result = ModPackList.FetchPackList(Url)
                RunInUi(
                Sub()
                    Packs = Result
                    RenderList()
                    If Result.Count = 0 Then
                        SetState("清单已获取，但不包含任何有效条目。", IsError:=True)
                        Hint("拉取成功，但清单里没有任何整合包！", HintType.Red)
                    Else
                        SetState($"共 {Result.Count} 个整合包。")
                        Hint($"拉取成功！共 {Result.Count} 个整合包。", HintType.Green)
                    End If
                End Sub)
            Catch ex As Exception
                ex.ThrowIfCanceled()
                '这里不弹错误框：拉取失败是 CDN 偶发超时，属于预期内的情况，
                '在页面内提示并提供重试即可，不该打断用户。
                Logger.Warn(ex, $"加载公会整合包清单失败（{Url}）")
                RunInUi(
                Sub()
                    Hint("拉取失败！请检查你的网络，或检查资源服务器状态！", HintType.Red)
                    If Packs.Count > 0 Then
                        SetState($"加载失败（{ex.Message}）" & vbCrLf &
                                 $"以下是上次成功获取的 {Packs.Count} 个整合包，可稍后点「刷新」重试。", IsError:=True)
                    Else
                        SetState($"加载失败：{ex.Message}" & vbCrLf & "可稍后点「刷新」重试。", IsError:=True)
                    End If
                End Sub)
            End Try
        End Sub)
    End Sub

    Private Sub SetState(Text As String, Optional IsError As Boolean = False)
        LabListState.Text = Text
        LabListState.Foreground = If(IsError, New MyColor(200, 60, 60), New MyColor(115, 115, 115))
    End Sub

    ''' <summary>
    ''' 按已加载的列表重建界面。
    ''' </summary>
    Private Sub RenderList()
        PanPackList.Children.Clear()
        For Each Pack In Packs
            Dim Item As New MyListItem With {
                .Title = Pack.Name & Pack.DisplayVersion,
                .Info = Pack.InfoText,
                .Type = MyListItem.CheckType.None,
                .Height = 48,
                .Margin = New Thickness(0, 0, 0, 8),
                .Tag = Pack
            }
            '右侧下载图标按钮
            Dim BtnInstall As New MyIconButton With {
                .ToolTip = "下载并安装",
                .LogoScale = 0.8,
                .Tag = Pack,
                .Logo = Logo.IconButtonArrowDown
            }
            AddHandler BtnInstall.Click, AddressOf BtnInstall_Click
            Item.Buttons = New MyIconButton() {BtnInstall}
            AddHandler Item.Click, AddressOf ItemPack_Click
            PanPackList.Children.Add(Item)
        Next
    End Sub

    Private Sub ItemPack_Click(sender As Object, e As MouseButtonEventArgs)
        Dim Item = CType(sender, MyListItem)
        Dim Pack = CType(Item.Tag, ModPackList.PackEntry)
        StartInstall(Pack)
        e.Handled = True
    End Sub

    '右侧按钮是 MyIconButton（见 RenderList），不要写成 MyButton
    Private Sub BtnInstall_Click(sender As Object, e As EventArgs)
        Dim Pack = CType(CType(sender, MyIconButton).Tag, ModPackList.PackEntry)
        StartInstall(Pack)
    End Sub

    ''' <summary>
    ''' 询问目标版本名后开始安装。
    ''' </summary>
    Private Sub StartInstall(Pack As ModPackList.PackEntry)
        If Pack Is Nothing Then Return
        Try
            '询问版本名，与资源页整合包安装的行为保持一致
            Dim PackName As String = Pack.Name.Replace("\", "＼").Replace("/", "／").Replace("|", "｜").Replace(":", "：").
                Replace("<", "＜").Replace(">", "＞").Replace("*", "＊").Replace("?", "？").Replace("""", "")
            Dim Validate As New ValidateFolderName(McFolderSelected & "versions")
            If Validate.Validate(PackName) <> "" Then PackName = ""
            Dim InstanceName As String = MyMsgBoxInput("输入版本名称", "", PackName, New System.Collections.ObjectModel.Collection(Of Validate) From {Validate})
            If String.IsNullOrEmpty(InstanceName) Then Return

            ModPackList.InstallPack(Pack, InstanceName)
            FrmMain.PageChange(FormMain.PageType.TaskManager)
        Catch ex As Exception
            Logger.Error(ex, $"启动公会整合包安装失败（{Pack.Name}）")
            Hint("无法开始安装：" & ex.Message, HintType.Red)
        End Try
    End Sub

End Class
