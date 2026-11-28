' 本分支（PCL2-DLPatched）：公会整合包列表。
' 从 CDN 上的一个 JSON 清单读取可安装的整合包，支持一键下载安装。
Imports System.Collections.ObjectModel

Public Module ModPackList

    '公会整合包清单的默认地址
    '清单格式见 MRPACK-CDN.md；此处仅做只读拉取，不涉及任何鉴权。
    Public Const PackListDefaultUrl As String = "https://mc-cdn.xuanjian.top/packs/index.json"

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
        Dim Json As JToken = NetRequestByClient(Url, RequireJson:=True).DeserializeJson()
        Dim Result = ParsePackList(Json)
        Logger.Info($"公会整合包清单解析完成，共 {Result.Count} 个")
        Return Result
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
