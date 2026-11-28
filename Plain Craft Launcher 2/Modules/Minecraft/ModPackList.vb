' 本分支（PCL2-DLPatched）：公会整合包列表。
' 从 CDN 上的一个 JSON 清单读取可安装的整合包，支持一键下载安装。
Imports System.Collections.ObjectModel

Public Module ModPackList

    '公会整合包清单的默认地址
    '清单格式见 MRPACK-CDN.md；此处仅做只读拉取，不涉及任何鉴权。
    Public Const PackListDefaultUrl As String = "https://mc-cdn.xuanjian.top/mods/packs/index.json"

    ''' <summary>
    ''' 清单中的单个整合包条目。
    ''' </summary>
    Public Class PackEntry
        ''' <summary>显示名称。</summary>
        Public Property Name As String = ""
        ''' <summary>版本号，如 1.0.0。</summary>
        Public Property Version As String = ""
        ''' <summary>一句话简介。</summary>
        Public Property Summary As String = ""
        ''' <summary>整合包文件的完整地址。</summary>
        Public Property Url As String = ""
        ''' <summary>该整合包所基于的游戏版本，仅用于显示。</summary>
        Public Property GameVersion As String = ""
        ''' <summary>更新日期，仅用于显示。</summary>
        Public Property Updated As String = ""

        Public ReadOnly Property DisplayVersion As String
            Get
                Return If(String.IsNullOrWhiteSpace(Version), "", " v" & Version)
            End Get
        End Property

        Public ReadOnly Property InfoText As String
            Get
                Dim Parts As New List(Of String)
                If Not String.IsNullOrWhiteSpace(GameVersion) Then Parts.Add("MC " & GameVersion)
                If Not String.IsNullOrWhiteSpace(Updated) Then Parts.Add(Updated)
                If Not String.IsNullOrWhiteSpace(Summary) Then Parts.Add(Summary)
                Return Parts.Join(" · ")
            End Get
        End Property

        ''' <summary>
        ''' 由清单 JSON 中的一项构造条目。缺失字段一律容错，不抛异常。
        ''' </summary>
        Public Shared Function FromJson(Item As JObject) As PackEntry
            If Item Is Nothing Then Return Nothing
            Dim Entry As New PackEntry With {
                .Name = If(Item("name"), "").ToString.Trim,
                .Version = If(Item("version"), "").ToString.Trim,
                .Summary = If(Item("summary"), "").ToString.Trim,
                .Url = If(Item("url"), "").ToString.Trim,
                .GameVersion = If(Item("gameVersion"), "").ToString.Trim,
                .Updated = If(Item("updated"), "").ToString.Trim
            }
            '名称与地址是必需的，缺失则视为无效条目
            If String.IsNullOrWhiteSpace(Entry.Name) OrElse String.IsNullOrWhiteSpace(Entry.Url) Then Return Nothing
            Return Entry
        End Function
    End Class

    ''' <summary>
    ''' 解析清单。接受两种写法：
    ''' 1. 直接是数组：[ { "name": ..., "url": ... }, ... ]
    ''' 2. 带包装对象：{ "packs": [ ... ] }
    ''' 两者的无效条目都会被静默跳过，避免因为一条错误导致整张列表不可用。
    ''' </summary>
    Public Function ParsePackList(Json As JToken) As List(Of PackEntry)
        Dim Result As New List(Of PackEntry)
        If Json Is Nothing Then Return Result
        Dim Items As JArray = Nothing
        If Json.Type = JTokenType.Array Then
            Items = CType(Json, JArray)
        ElseIf Json.Type = JTokenType.Object AndAlso Json("packs") IsNot Nothing AndAlso Json("packs").Type = JTokenType.Array Then
            Items = CType(Json("packs"), JArray)
        End If
        If Items Is Nothing Then Return Result
        For Each Item As JToken In Items
            If Item.Type <> JTokenType.Object Then Continue For
            Dim Entry = PackEntry.FromJson(CType(Item, JObject))
            If Entry IsNot Nothing Then Result.Add(Entry)
        Next
        Return Result
    End Function

    ''' <summary>
    ''' 读取设置中的清单地址，未配置时使用默认地址。
    ''' </summary>
    Public Function GetPackListUrl() As String
        Dim Saved As String = Settings.Get(Of String)("ToolPackListUrl")
        If String.IsNullOrWhiteSpace(Saved) Then Return PackListDefaultUrl
        Return Saved.Trim
    End Function

    ''' <summary>
    ''' 从网络下载并解析整合包清单。必须在工作线程调用。
    ''' </summary>
    Public Function FetchPackList(Optional Url As String = Nothing) As List(Of PackEntry)
        If String.IsNullOrWhiteSpace(Url) Then Url = GetPackListUrl()
        If Not (Url.StartsWithF("http://", True) OrElse Url.StartsWithF("https://", True)) Then
            Throw New Exception("整合包清单地址需要以 http:// 或 https:// 开头")
        End If
        Logger.Info($"正在获取公会整合包清单：{Url}")
        '不要求服务端返回 application/json：部分 CDN 会返回 application/octet-stream 或 text/plain，
        '而清单本身是可解析的 JSON，没必要因此判定失败。
        '部分 CDN 会偶发超时（同一地址时而秒回、时而卡死），所以这里走带重试的版本。
        Dim Raw As String
        Try
            Raw = NetRequestByClientRetry(Url)
        Catch ex As Exception
            ex.ThrowIfCanceled()
            Throw New Exception($"拉取清单超时或不稳定（{Url}）。CDN 有时无响应，稍后点「刷新」重试即可。", ex)
        End Try
        Dim Json As JToken
        Try
            Json = StripJsonComments(Raw).DeserializeJson()
        Catch ex As Exception
            Throw New Exception("清单不是合法的 JSON，请检查是否漏了逗号、引号或括号", ex)
        End Try
        Dim Result = ParsePackList(Json)
        If Result.Count = 0 Then
            '能解析但没有有效条目，通常是把字段名写错或漏了大小写
            Throw New Exception("清单已获取，但没有任何有效条目（请检查每项是否都有 name 与 url）")
        End If
        Logger.Info($"公会整合包清单解析完成，共 {Result.Count} 个")
        Return Result
    End Function

    ''' <summary>
    ''' 去掉 JSON 中的 // 行注释与 /* */ 块注释。
    ''' 标准 JSON 不支持注释，但手写清单时注释很有用，所以在这里宽松处理。
    ''' 字符串内部的 // 与 /*（例如 https://）会被正确保留。
    ''' </summary>
    Public Function StripJsonComments(Text As String) As String
        If String.IsNullOrEmpty(Text) Then Return Text
        Dim Builder As New Text.StringBuilder(Text.Length)
        Dim InString As Boolean = False
        Dim Escaped As Boolean = False
        Dim Index As Integer = 0
        While Index < Text.Length
            Dim C As Char = Text(Index)
            If InString Then
                Builder.Append(C)
                If Escaped Then
                    Escaped = False
                ElseIf C = "\"c Then
                    Escaped = True
                ElseIf C = """"c Then
                    InString = False
                End If
                Index += 1
                Continue While
            End If
            If C = """"c Then
                InString = True
                Builder.Append(C)
                Index += 1
                Continue While
            End If
            '块注释
            If C = "/"c AndAlso Index + 1 < Text.Length AndAlso Text(Index + 1) = "*"c Then
                Dim EndPos As Integer = Text.IndexOf("*/", Index + 2, StringComparison.Ordinal)
                If EndPos < 0 Then Exit While
                Index = EndPos + 2
                Continue While
            End If
            '行注释
            If C = "/"c AndAlso Index + 1 < Text.Length AndAlso Text(Index + 1) = "/"c Then
                Dim EndPos As Integer = Text.IndexOf(vbLf, Index)
                If EndPos < 0 Then Exit While
                Index = EndPos
                Continue While
            End If
            Builder.Append(C)
            Index += 1
        End While
        '去掉注释后可能留下尾随逗号（如 [1, //注释\n ]），一并处理
        Return System.Text.RegularExpressions.Regex.Replace(
            Builder.ToString(), ",(\s*[\]}])", "$1")
    End Function

    ''' <summary>
    ''' 下载并安装指定整合包。必须在工作线程调用。
    ''' </summary>
    ''' <param name="Entry">要安装的条目。</param>
    ''' <param name="InstanceName">目标版本名；若为 Nothing 则由整合包自身或用户输入决定。</param>
    Public Function InstallPack(Entry As PackEntry, InstanceName As String) As LoaderCombo(Of String)
        If Entry Is Nothing Then Throw New ArgumentNullException(NameOf(Entry))
        If String.IsNullOrWhiteSpace(Entry.Url) Then Throw New Exception("该整合包没有提供下载地址")

        '确定落盘位置。放在版本文件夹内，安装完成后由 ModpackInstall 自行清理。
        Dim SafeName As String = Entry.Name
        For Each Bad As Char In IO.Path.GetInvalidFileNameChars()
            SafeName = SafeName.Replace(Bad, "_"c)
        Next
        Dim TempFile As String = $"{PathTemp}{SafeName}.mrpack"
        DirectoryUtils.Create(PathTemp)

        Dim LoaderName As String = $"公会整合包下载：{Entry.Name} "
        Dim Loaders As New List(Of LoaderBase)

        '下载整合包文件本体
        Loaders.Add(New LoaderDownload("下载整合包文件", {
            New NetFile({Entry.Url}, TempFile)
        }) With {.ProgressWeight = 10, .Block = True})

        '触发安装。ModpackInstall 会在工作线程中返回一个新的加载器。
        Loaders.Add(New LoaderTask(Of Integer, Integer)("准备安装整合包",
        Sub()
            If Not FileUtils.Exists(TempFile) Then Throw New Exception("整合包文件下载失败")
            ModpackInstall(TempFile, InstanceName)
        End Sub) With {.ProgressWeight = 0.1})

        '启动。整体跟随任务管理器显示。
        Dim Loader As New LoaderCombo(Of String)(LoaderName, Loaders) With {.OnStateChanged =
        Sub(MyLoader)
            Select Case MyLoader.State
                Case LoadState.Failed
                    Hint(MyLoader.Name & "失败：" & MyLoader.Error.GetDisplay(False), HintType.Red)
                Case LoadState.Canceled
                    Hint(MyLoader.Name & "已取消！", HintType.Blue)
            End Select
        End Sub}
        Loader.Start(McFolderSelected & "versions\")
        LoaderTaskbarAdd(Loader)
        FrmMain.BtnExtraDownload.ShowRefresh()
        Return Loader
    End Function

End Module
