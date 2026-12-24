
Imports System.Buffers
Imports System.ComponentModel
Imports System.IO
Imports System.Text
Imports LibVLCSharp.Shared
Imports MetaBrainz.MusicBrainz
Imports NAudio.Dsp
Imports NAudio.Wave
Imports NAudioBridge
Imports Newtonsoft.Json.Linq
Imports Skye
Imports Skye.Contracts
Imports Skye.UI
Imports SkyeMusic.LiveAudioServer
Imports SkyeMusic.My

Public Class Player

    ' DECLARATIONS
    Private Enum DisplayMode
        None
        Lyrics
        AlbumArt
        Video
        Visualizer
    End Enum
    Private MeterAudioEngine As WasapiAudioEngine 'Audio Capture for Meters
    Private MeterPeakLeft As Single, MeterPeakRight As Single
    Private MeterLastUpdate As DateTime = DateTime.MinValue
    Private _lastStaleMeterLog As DateTime = DateTime.MinValue 'Last time the meter log was updated
    Private _lastRestartAttempt As DateTime = DateTime.MinValue
    Private mMove As Boolean = False 'For Moving the Form
    Private mOffset, mPosition As System.Drawing.Point 'For Moving the Form
    Private TipPlayerEX As Skye.UI.ToolTipEX 'Tooltip for Player Controls
    Private TipVolume As Skye.UI.ToolTipEX 'Tooltip for Volume Button
    Private TipLV As Skye.UI.ToolTipEX 'Tooltip for Playlist ListView
    Private _lastDisplayMode As DisplayMode = DisplayMode.None
    Private _lastRealState As FormWindowState = FormWindowState.Normal 'Last real state of the form (not minimized)
    Private _handledClose As Boolean = False 'Indicates if the close event has been handled
    Friend PlayState As PlayStates = PlayStates.Stopped 'Status of the currently playing song
    Private CurrentMediaType As App.MediaSourceTypes 'Type of the current playing media
    Private Mute As Boolean = False 'True if the player is muted
    Private IsFocused As Boolean = True 'Indicates if the player is focused
    Private AlbumArtCount As Byte = 0 'Number of album art available
    Private AlbumArtIndex As Byte = 0 'Index of the current album art
    Private AlbumArt As Image = Nothing 'Current Album Art
    Private TrackBarScale As Int16 = 100 'TrackBar Scale for Position
    Private RandomHistory As New Generic.List(Of String) 'History of played items for shuffle play mode
    Private RandomHistoryIndex As Integer = 0 'Index for the shuffle history
    Private CurrentAccentColor As Color 'Current Windows Accent Color
    Private AutoNext As Boolean = False 'Used by Plays Database System to indicate if the player will automatically play the next item.
    Private PausedAt As DateTime? = Nothing 'Used by Plays Database System to track when the player was paused.
    Private TotalPausedDuration As TimeSpan = TimeSpan.Zero 'Used by Plays Database System to track total paused duration.
    Friend Queue As New Generic.List(Of String) 'Queue of items to play

    ' Timers
    Private PicBoxAlbumArtClickTimer As Timer 'Timer for differentiating between clicks and double-clicks on Album Art
    Private WithEvents TimerPlaylistAutoSave As New System.Windows.Forms.Timer() With {.Interval = 3000} 'Timer for auto-saving the playlist after changes

    ' Events
    Friend Event TitleChanged(newTitle As String)
    Friend Event PlaylistChanged()
    Friend Event PositionChanged(position As Integer, duration As Integer, isStream As Boolean)

    ' Properties
    ''' <summary>
    ''' Dynamically retrieves the current index of the Path column.
    ''' Returns -1 if the column is missing.
    ''' </summary>
    Private ReadOnly Property PlaylistPathColumnIndex As Integer
        Get
            If LVPlaylist IsNot Nothing Then
                Return LVPlaylist.Columns("Path").Index
            End If
            Return -1 ' Column not found
        End Get
    End Property

    ' Sort Orders
    Private PlaylistTitleSort As SortOrder = SortOrder.None
    Private PlaylistPathSort As SortOrder = SortOrder.None
    Private PlaylistRatingSort As SortOrder = SortOrder.None
    Private PlaylistPlayCountSort As SortOrder = SortOrder.None
    Private PlaylistLastPlayedSort As SortOrder = SortOrder.None
    Private PlaylistFirstPlayedSort As SortOrder = SortOrder.None
    Private PlaylistAddedSort As SortOrder = SortOrder.None

    ' Lyrics
    Public Class TimedLyric
        Public Property Time As TimeSpan
        Public Property Text As String
    End Class
    Private Lyrics As Boolean = False 'Indicates if the lyrics are active
    Private HasLyrics As Boolean = False 'Indicates if the current playing item has lyrics available
    Private HasLyricsSynced As Boolean = False 'Indicates if the current playing item has synced lyrics available
    Private LyricsText As String = String.Empty 'Lyrics text for unsynced lyrics
    Private LyricsSynced As List(Of TimedLyric) 'Lyrics for synced lyrics
    Private LastLyricsIndex As Integer = -1 'Last index used for synced lyrics

    ' FullScreen
    Private frmFullScreen As Form 'Fullscreen Form
    Private fullscreenOriginalParent As Control 'Original Parent Control of VLC Viewer
    Private fullscreenOriginalBounds As Rectangle 'Original Bounds of VLC Viewer
    Private _FullScreen As Boolean = False
    Private Property FullScreen As Boolean 'Indicates if the player is in fullscreen mode
        Get
            Return _FullScreen
        End Get
        Set(value As Boolean)
            If _FullScreen <> value Then
                If value AndAlso App.VideoExtensionDictionary.ContainsKey(Path.GetExtension(_player.Path)) Then
                    _FullScreen = True
                Else
                    _FullScreen = False
                End If
                SetFullScreen()
            End If
        End Set
    End Property

    ' Watcher Property
    Private _watchernotification As String
    <System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Friend Property WatcherNotification As String
        Get
            Return _watchernotification
        End Get
        Set(value As String)
            _watchernotification = value
            If Not String.IsNullOrWhiteSpace(_watchernotification) Then ShowStatusMessage(_watchernotification)
        End Set
    End Property

    ' Playlist
    Private _currentPlaylist As String = Nothing ' Private backing field for the active playlist
    Private _playlistDirty As Boolean = False 'Indicates if the playlist has been modified and needs to be saved
    <DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Private Property CurrentPlaylist As String ' The active playlist property that automates the save/load cycle
        Get
            Return _currentPlaylist
        End Get
        Set(value As String)
            If String.IsNullOrEmpty(value) Then Return
            If _currentPlaylist = value Then Return ' No change needed

            ' CRITICAL STARTUP GUARD:
            ' If _currentPlaylist is empty/null, this is the initial startup assignment. 
            ' Do NOT run SavePlaylist() here, because there is no previous playlist to save!
            If Not String.IsNullOrEmpty(_currentPlaylist) Then
                SavePlaylist()
            End If

            _currentPlaylist = value

            StopVoice()
            LoadPlaylist()
            ClearPlaylistTitles()
            SetPlaylistSortState()
            RefreshSpeechGrammar()
            InitializeVoice()
            Debug.WriteLine($"[PLAYLIST] Switched to: {_currentPlaylist}")
        End Set
    End Property
    Private PlaylistItemMove As ListViewItem 'Item being moved in the playlist
    Private PlaylistSearchTitle As String 'Title for Playlist Search
    Private PlaylistSearchItems As New List(Of ListViewItem) 'Items found in the playlist search
    Friend PlaylistCurrentText As String 'Text of the current playlist item
    Private IsLoadingPlaylistColumns As Boolean = False 'Indicates if the playlist columns are being loaded
    Private TipPlaylist As Skye.UI.ToolTipEX 'Tooltip for Playlist
    Private TipCMPlaylist As Skye.UI.ToolTipEX 'Tooltip for Context Menu of Playlist

    ' Player Interface
    Private _player As Skye.Contracts.IMediaPlayer 'Media Player Interface
    Private VLCHook As VLCViewerHook 'Hook for VLC Viewer Control
    Public Class VLCPlayer
        Implements IMediaPlayer, IDisposable

        Private ReadOnly _libVLC As LibVLC
        Private ReadOnly _mediaPlayer As MediaPlayer
        Private _currentMedia As Media
        Private _currentPath As String
        Private _transitionGate As Integer = 0 'simple reentrancy guard

        Public Sub New(_invoker As Form)
            Dim aoutArg As String = If(App.IsVolumeBoostEnabled, "--aout=directsound", "--aout=wasapi")
            Dim args As String() = {
                aoutArg,                        ' wasapi or directsound"
                "--no-audio-time-stretch",      'can reduce distortion on pitch correction
                "--audio-resampler=soxr",       'higher quality resampler
                "--file-caching=1000",          '1 second buffer for local files
                "--network-caching=1500"}       'if streaming

            _libVLC = New LibVLC(args)
            _mediaPlayer = New MediaPlayer(_libVLC)

            AddHandler _mediaPlayer.Playing,
                Sub(sender, e)
                    _invoker.BeginInvoke(Sub()
                                             RaiseEvent PlaybackStarted()
                                         End Sub)
                End Sub
            AddHandler _mediaPlayer.EndReached,
                 Sub(sender, e)
                     _invoker.BeginInvoke(Sub()
                                              RaiseEvent PlaybackEnded()
                                          End Sub)
                 End Sub

        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            _mediaPlayer.Stop()
            _mediaPlayer.Dispose()
            If _currentMedia IsNot Nothing Then
                _currentMedia.Dispose()
                _currentMedia = Nothing
            End If
            _libVLC.Dispose()
        End Sub

        Public Sub Play(path As String) Implements IMediaPlayer.Play
            If Threading.Interlocked.Exchange(_transitionGate, 1) = 1 Then Exit Sub 'Already transitioning; ignore duplicate calls
            Try

                ' Stop current playback first
                _mediaPlayer.Stop()

                ' Dispose old media safely
                If _currentMedia IsNot Nothing Then
                    _currentMedia.Dispose()
                    _currentMedia = Nothing
                End If

                ' Create and keep the new media alive
                _currentPath = path
                _currentMedia = New Media(_libVLC, path, FromType.FromPath)

                ' Attach and play
                _mediaPlayer.Media = _currentMedia
                _mediaPlayer.Play()

            Finally
                Threading.Interlocked.Exchange(_transitionGate, 0)
            End Try
        End Sub
        Public Sub Play(uri As Uri) Implements IMediaPlayer.Play
            If Threading.Interlocked.Exchange(_transitionGate, 1) = 1 Then Exit Sub 'Already transitioning; ignore duplicate calls
            Try

                ' Stop current playback first
                _mediaPlayer.Stop()

                ' Dispose old media safely
                If _currentMedia IsNot Nothing Then
                    _currentMedia.Dispose()
                    _currentMedia = Nothing
                End If

                ' Create and keep the new media alive
                _currentPath = uri.ToString
                _currentMedia = New Media(_libVLC, uri)

                ' Attach and play
                _mediaPlayer.Media = _currentMedia
                _mediaPlayer.Play()

            Finally
                Threading.Interlocked.Exchange(_transitionGate, 0)
            End Try
        End Sub
        Public Sub Play() Implements IMediaPlayer.Play
            _mediaPlayer.Play()
        End Sub
        Public Sub Pause() Implements IMediaPlayer.Pause
            _mediaPlayer.Pause()
        End Sub
        Public Sub [Stop]() Implements IMediaPlayer.Stop
            _mediaPlayer.Stop()
        End Sub

        Public ReadOnly Property MediaPlayer As MediaPlayer
            Get
                Return _mediaPlayer
            End Get
        End Property
        Public ReadOnly Property HasMedia As Boolean Implements IMediaPlayer.HasMedia
            Get
                Return (_mediaPlayer IsNot Nothing) AndAlso (_mediaPlayer.Media IsNot Nothing)
            End Get
        End Property
        Public ReadOnly Property Path As String Implements IMediaPlayer.Path
            Get
                Return _currentPath
            End Get
        End Property
        Public Property Volume As Integer Implements IMediaPlayer.Volume
            Get
                Return _mediaPlayer.Volume
            End Get
            Set(value As Integer)
                _mediaPlayer.Volume = value
            End Set
        End Property
        Public Property Position As Double Implements IMediaPlayer.Position
            Get
                Return _mediaPlayer.Time / 1000.0
            End Get
            Set(value As Double)
                _mediaPlayer.Time = CInt(value * 1000)
            End Set
        End Property
        Public ReadOnly Property Duration As Double Implements IMediaPlayer.Duration
            Get
                Return _mediaPlayer.Length / 1000.0
            End Get
        End Property
        Public ReadOnly Property VideoWidth As Integer Implements IMediaPlayer.VideoWidth
            Get
                Dim w As UInteger, h As UInteger
                If _mediaPlayer.Size(0, w, h) Then
                    Return CInt(w)
                Else
                    Return 0
                End If
            End Get
        End Property
        Public ReadOnly Property VideoHeight As Integer Implements IMediaPlayer.VideoHeight
            Get
                Dim w As UInteger, h As UInteger
                If _mediaPlayer.Size(0, w, h) Then
                    Return CInt(h)
                Else
                    Return 0
                End If
            End Get
        End Property
        Public ReadOnly Property AspectRatio As Double Implements IMediaPlayer.AspectRatio
            Get
                Return If(VideoHeight > 0, CDbl(VideoWidth) / VideoHeight, 0)
            End Get
        End Property

        Public Event PlaybackStarted() Implements IMediaPlayer.PlaybackStarted
        Public Event PlaybackEnded() Implements IMediaPlayer.PlaybackEnded

    End Class
    Public Class VLCViewerHook
        Inherits NativeWindow

        Public Event SingleClick(pt As Point)
        Public Event DoubleClick(pt As Point)
        Public Event RightClick(pt As Point)

        Private lastClick As DateTime = DateTime.MinValue
        Private clickTimer As Timer

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = WinAPI.WM_PARENTNOTIFY Then
                Select Case m.WParam.ToInt32()
                    Case WinAPI.WM_LBUTTONDOWN
                        HandleClick()
                    Case WinAPI.WM_RBUTTONDOWN
                        RaiseEvent RightClick(Cursor.Position)
                End Select
            End If
            MyBase.WndProc(m)
        End Sub

        Private Sub HandleClick()
            Dim now = DateTime.Now
            If (now - lastClick).TotalMilliseconds <= SystemInformation.DoubleClickTime Then
                'Second click within double‑click interval → double‑click
                If clickTimer IsNot Nothing Then
                    clickTimer.Stop()
                    clickTimer.Dispose()
                    clickTimer = Nothing
                End If
                RaiseEvent DoubleClick(Cursor.Position)
                lastClick = DateTime.MinValue
            Else
                'First click → start a timer to see if a second one follows
                lastClick = now
                clickTimer = New Timer With {
                    .Interval = SystemInformation.DoubleClickTime}
                AddHandler clickTimer.Tick,
                Sub()
                    clickTimer.Stop()
                    clickTimer.Dispose()
                    clickTimer = Nothing
                    'No second click arrived → treat as single click
                    RaiseEvent SingleClick(Cursor.Position)
                End Sub
                clickTimer.Start()
            End If
        End Sub
    End Class
    Private Function GetVLCChild(parent As IntPtr) As IntPtr
        Dim h As IntPtr = IntPtr.Zero
        Do
            h = WinAPI.FindWindowEx(parent, h, Nothing, Nothing)
            If h = IntPtr.Zero Then Exit Do

            Dim sb As New StringBuilder(256)
            WinAPI.GetClassName(h, sb, sb.Capacity)
            If sb.ToString().StartsWith("VLC video main") Then
                Return h
            End If
        Loop
        Return IntPtr.Zero
    End Function

    ' Now Playing
    Friend NowPlaying As New NowPlayingService()
    Friend Class NowPlayingService
        Public Event Changed(newValue As String)

        Private _text As String = ""

        Public Property Text As String
            Get
                Return _text
            End Get
            Set(value As String)
                If _text <> value Then
                    _text = value
                    RaiseEvent Changed(value)
                End If
            End Set
        End Property
    End Class
    Friend Interface IMetadataProvider
        Function GetNowPlayingAsync(streamUrl As String) As Task(Of String)
    End Interface
    Friend Class SomaFMMetadataProvider
        Implements IMetadataProvider

        Public Async Function GetNowPlayingAsync(streamUrl As String) As Task(Of String) _
        Implements IMetadataProvider.GetNowPlayingAsync

            Try
                ' Extract channel ID
                Dim parts = streamUrl.Split("/"c)
                Dim last = parts(parts.Length - 1)
                Dim channelId = last.Split("-"c)(0).ToLower()

                Dim apiUrl = $"https://somafm.com/songs/{channelId}.json"

                ' Use your global HttpClient
                Dim json = Await App.Http.GetStringAsync(apiUrl)
                Dim data = JObject.Parse(json)

                Dim song = data("songs")(0)

                Dim artist = song("artist")?.ToString()
                Dim title = song("title")?.ToString()

                If App.Settings.PlaylistTitleRemoveSpaces Then
                    If Not String.IsNullOrWhiteSpace(artist) Then artist = artist.Replace(" ", "")
                    If Not String.IsNullOrWhiteSpace(title) Then title = title.Replace(" ", "")
                End If

                If Not String.IsNullOrWhiteSpace(artist) Then
                    Return $"{artist}{App.Settings.PlaylistTitleSeparator}{title}"
                End If

                Return title

            Catch
                Return Nothing
            End Try
        End Function

    End Class

    ' Voice
    Private ReadOnly refreshLockVoiceGrammar As New System.Threading.SemaphoreSlim(1, 1)

    ' Audio Streaming
    Dim _currentStreamState As LiveAudioServer.StreamingState = LiveAudioServer.StreamingState.Stopped ' Current state of the audio streaming server
    Dim _currentStreamMessage As String = "" ' Current message associated with the streaming state

    ' Visualizer Interface
    Friend Visualizer As Boolean = False 'Indicates if the visualizer is active
    Friend VisualizerHost As VisualizerHostClass 'Host for Visualizers
    Private VisualizerEngine As VisualizerAudioEngine 'Audio Engine for Visualizers
    Friend MiniPlayerVisualizer As IVisualizer
    Private Sub VisualizerOn() 'Turn on the Visualizer
        If Not Visualizer Then
            Visualizer = True
            LyricsOff()
            MIVisualizer.BackColor = Skye.WinAPI.GetSystemColor(Skye.WinAPI.COLOR_HIGHLIGHT)
        End If
    End Sub
    Friend Sub VisualizerOff() 'Turn off the Visualizer
        If Visualizer Then
            Visualizer = False
            MIVisualizer.BackColor = Color.Transparent
        End If
    End Sub
    Friend Sub ToggleVisualizer() 'Toggle the Visualizer On/Off
        If Visualizer Then
            VisualizerOff()
        Else
            VisualizerOn()
        End If
        ShowMedia()
    End Sub
    Friend Interface IVisualizer 'Visualizer Interface

        ReadOnly Property Name As String
        ReadOnly Property DockedControl As Control

        Sub Start()
        Sub [Stop]()
        Sub Update(audioData As Single()) ' for FFT magnitudes
        Sub UpdateWaveform(audioSamples As Single()) ' for raw waveform
        Sub Resize(width As Integer, height As Integer)

    End Interface
    Friend Interface ICircularVisualizerHint
        ReadOnly Property MiniPlayerSafeScale As Single
    End Interface
    Friend Class VisualizerHostClass 'Host for Visualizers
        Private ReadOnly visualizers As Dictionary(Of String, IVisualizer)
        Private currentVisualizer As IVisualizer
        Private ReadOnly ownerForm As Player
        Private ReadOnly hostPanel As Panel

        'Properties
        Public ReadOnly Property ActiveVisualizerName As String
            Get
                Return If(currentVisualizer IsNot Nothing, currentVisualizer.Name, String.Empty)
            End Get
        End Property

        'Constructor
        Public Sub New(owner As Player, panel As Panel)
            ownerForm = owner
            hostPanel = panel
            visualizers = New Dictionary(Of String, IVisualizer)(StringComparer.OrdinalIgnoreCase)
            AddHandler App.ThemeChanged, AddressOf OnThemeChanged
        End Sub

        'Handlers
        Private Sub OnThemeChanged(sender As Object, e As EventArgs)
            'Update background colors when theme changes
            If currentVisualizer IsNot Nothing Then
                currentVisualizer.DockedControl.BackColor = App.CurrentTheme.BackColor
            End If
            hostPanel.BackColor = App.CurrentTheme.BackColor
        End Sub
        Private Sub OnMouseClick(sender As Object, e As MouseEventArgs)
            If e.Button = MouseButtons.Right Then
                ShowVisualizerMenu()
            Else
                ownerForm.LVPlaylist.Focus()
            End If
        End Sub
        Private Sub OnMouseDoubleClick(sender As Object, e As MouseEventArgs)
            App.FrmPlayer.ToggleMaximized()
            ownerForm.LVPlaylist.Focus()
        End Sub

        'Methods
        Public Sub Register(v As IVisualizer)
            visualizers(v.Name) = v
        End Sub
        Public Function CheckName(name As String) As String
            If visualizers.ContainsKey(name) Then
                Return name
            Else
                Return visualizers("Rainbow Bar").Name
            End If
        End Function
        Public Sub Activate(name As String)
            If visualizers.ContainsKey(name) Then
                LoadVisualizer(visualizers(name))
            End If
        End Sub
        Public Sub LoadVisualizer(v As IVisualizer)
            'Stop and clear old visualizer
            If currentVisualizer IsNot Nothing Then
                Dim oldCtrl As Control = currentVisualizer.DockedControl
                RemoveHandler oldCtrl.MouseClick, AddressOf Me.OnMouseClick
                RemoveHandler oldCtrl.MouseDoubleClick, AddressOf Me.OnMouseDoubleClick
                currentVisualizer.Stop()
                hostPanel.Controls.Clear()
            End If

            currentVisualizer = v

            Dim ctrl As Control = v.DockedControl
            ctrl.Dock = DockStyle.Fill
            ctrl.BackColor = App.CurrentTheme.BackColor
            ctrl.TabStop = False

            'Attach handlers for right-click and double‑click and keydown
            AddHandler ctrl.MouseClick, AddressOf Me.OnMouseClick
            AddHandler ctrl.MouseDoubleClick, AddressOf Me.OnMouseDoubleClick
            AddHandler ctrl.GotFocus,
                Sub(s, e)
                    ownerForm.Focus()
                End Sub

            hostPanel.Controls.Add(ctrl)
            v.Start()

            ' Create a separate instance for the mini player
            Dim miniV = CType(Activator.CreateInstance(v.GetType()), IVisualizer)
            App.FrmPlayer.MiniPlayerVisualizer = miniV
            ' If the mini player is open, attach it
            If App.FrmMiniPlayer IsNot Nothing AndAlso Not App.FrmMiniPlayer.IsDisposed Then
                App.FrmMiniPlayer.AttachVisualizer(miniV)
                miniV.Start()
            End If

        End Sub
        Public Sub FeedAudio(data As Single())
            currentVisualizer?.Update(data)
        End Sub
        Public Sub FeedWaveform(samples As Single())
            currentVisualizer?.UpdateWaveform(samples)
        End Sub
        Public Sub ResizeHost()
            currentVisualizer?.Resize(hostPanel.Width, hostPanel.Height)
        End Sub
        Public Sub ShowVisualizerMenu()
            Dim menu As New ContextMenuStrip With {
                .Font = App.CurrentTheme.SubBaseFont}
            App.ThemeMenu(menu)
            For Each vizName In visualizers.Keys
                Dim item As New ToolStripMenuItem(vizName) With {
                    .Font = menu.Font}

                'Mark the active one with a check
                If vizName.Equals(Me.ActiveVisualizerName, StringComparison.OrdinalIgnoreCase) Then
                    item.Checked = True
                End If

                AddHandler item.Click,
                    Sub(sender, e)
                        App.Settings.Visualizer = vizName
                        ownerForm.ShowMedia()
                    End Sub
                menu.Items.Add(item)
            Next

            'Show the menu at mouse position
            menu.Show(Cursor.Position)
        End Sub
        Public Sub SetVisualizersMenu()
            Dim menu As New ContextMenuStrip With {
                .Font = New Font(ownerForm.Font.FontFamily, 11)}
            App.ThemeMenu(menu)
            For Each vizName In visualizers.Keys
                Dim item As New ToolStripMenuItem(vizName) With {
                    .Font = menu.Font}
                AddHandler item.Click,
                    Sub(sender, e)
                        App.Settings.Visualizer = vizName
                        ownerForm.VisualizerOn()
                        ownerForm.ShowMedia()
                    End Sub
                menu.Items.Add(item)
            Next
            AddHandler menu.Opening,
                Sub(sender, e)
                    Dim s As ContextMenuStrip = CType(sender, ContextMenuStrip)
                    For Each tsmi As ToolStripMenuItem In s.Items
                        tsmi.Checked = False
                        If tsmi.Text.Equals(App.Settings.Visualizer, StringComparison.OrdinalIgnoreCase) Then
                            tsmi.Checked = True
                        End If
                    Next
                End Sub
            ownerForm.MIVisualizers.DropDown = menu
        End Sub
        Public Function GetVisualizerNames() As List(Of String)
            Return visualizers.Keys.ToList
        End Function
        Public Function GetTypeFromName(name As String) As Type
            If visualizers.ContainsKey(name) Then
                Return visualizers(name).GetType()
            End If
            Return Nothing
        End Function
        Public Sub SetHyperspaceTunnelParticleCount(count As Integer)
            Dim tunnel = TryCast(visualizers("Hyperspace Tunnel"), VisualizerHyperspaceTunnel)
            tunnel?.SetParticleCount(count)
        End Sub
        Public Sub SetStarFieldStarCount(count As Integer)
            Dim tunnel = TryCast(visualizers("Star Field"), VisualizerStarField)
            tunnel?.SetStarCount(count)
        End Sub

    End Class
    Private Class VisualizerAudioEngine
        Implements IDisposable

        ' Declarations
        Private ReadOnly visualizerHost As VisualizerHostClass
        Private audioBridge As WasapiAudioEngine
        Private isDisposed As Boolean

        ' Events
        Public Sub New(host As VisualizerHostClass)
            visualizerHost = host
            ' Instantiate the bridge internally so no external reference is needed
            audioBridge = New WasapiAudioEngine()
        End Sub
        Public Sub Dispose() Implements IDisposable.Dispose
            If Not isDisposed Then
                [Stop]()
                If audioBridge IsNot Nothing Then
                    audioBridge.Dispose()
                    audioBridge = Nothing
                End If
                isDisposed = True
            End If
        End Sub

        ' Handlers
        Private ReadOnly _uiContext As System.Threading.SynchronizationContext = System.Threading.SynchronizationContext.Current

        Private Sub OnAudioDataProcessed(sender As Object, e As AudioDataEventArgs)
            ' If called from background WASAPI thread, post cleanly to UI context
            If _uiContext IsNot Nothing AndAlso System.Threading.Thread.CurrentThread.ManagedThreadId <> 1 Then
                _uiContext.Post(Sub(state)
                                    Dim args = CType(state, AudioDataEventArgs)
                                    ProcessAudioOnUI(args)
                                End Sub, e)
                Return
            End If

            ProcessAudioOnUI(e)
        End Sub
        Private Sub ProcessAudioOnUI(e As AudioDataEventArgs)
            If visualizerHost Is Nothing Then Return

            Try
                ' Feed raw waveform to oscilloscope
                If e.Waveform IsNot Nothing AndAlso e.Waveform.Length > 0 Then
                    visualizerHost.FeedWaveform(e.Waveform)
                    App.FrmPlayer.MiniPlayerVisualizer?.UpdateWaveform(e.Waveform)
                End If

                ' Feed FFT magnitudes to spectrum analyzer
                If e.Magnitudes IsNot Nothing AndAlso e.Magnitudes.Length > 0 Then
                    visualizerHost.FeedAudio(e.Magnitudes)
                    App.FrmPlayer.MiniPlayerVisualizer?.Update(e.Magnitudes)
                End If
            Catch ex As Exception
                ' Isolates visualizer rendering glitches from audio capture
            End Try
        End Sub

        ' Methods
        Public Sub Start()
            If audioBridge IsNot Nothing Then
                ' Ensure clean handler wiring
                RemoveHandler audioBridge.AudioDataProcessed, AddressOf OnAudioDataProcessed
                AddHandler audioBridge.AudioDataProcessed, AddressOf OnAudioDataProcessed

                audioBridge.Start()
            End If
        End Sub
        Public Sub [Stop]()
            If audioBridge IsNot Nothing Then
                RemoveHandler audioBridge.AudioDataProcessed, AddressOf OnAudioDataProcessed
                audioBridge.Stop()
            End If
        End Sub

    End Class
    Private Class VisualizerRainbowBar
        Inherits UserControl
        Implements IVisualizer, ICircularVisualizerHint

        ' Declarations
        Private ReadOnly updateTimer As Timer
        Private audioData(), lastMagnitudes(), peakValues() As Single
        Private peakHold() As Integer
        Private hueOffset As Single = 0.0F

        ' Constructor
        Public Sub New()
            Me.DoubleBuffered = True
            updateTimer = New Timer With {.Interval = 33} '~30 FPS
            AddHandler updateTimer.Tick, AddressOf OnTick
        End Sub

        ' IVisualizer Implementation
        Public Overloads ReadOnly Property Name As String Implements IVisualizer.Name
            Get
                Return "Rainbow Bar"
            End Get
        End Property
        Public ReadOnly Property DockedControl As Control Implements IVisualizer.DockedControl
            Get
                Return Me
            End Get
        End Property
        Public Sub Start() Implements IVisualizer.Start
            updateTimer.Start()
        End Sub
        Public Sub [Stop]() Implements IVisualizer.Stop
            updateTimer.Stop()
        End Sub
        Public Overloads Sub Update(data As Single()) Implements IVisualizer.Update
            audioData = data
        End Sub
        Public Overloads Sub UpdateWaveform(samples As Single()) Implements IVisualizer.UpdateWaveform
            ' Not Implemented
        End Sub
        Public Shadows Sub Resize(width As Integer, height As Integer) Implements IVisualizer.Resize
        End Sub

        'ICircularVisualizerHint Implementation
        Public ReadOnly Property MiniPlayerSafeScale As Single Implements ICircularVisualizerHint.MiniPlayerSafeScale
            Get
                Return 1.0F
            End Get
        End Property

        ' Handlers
        Private Sub OnTick(sender As Object, e As EventArgs)
            Me.Invalidate()
        End Sub
        Protected Overrides Sub OnPaint(pe As PaintEventArgs)
            MyBase.OnPaint(pe)
            Dim g = pe.Graphics
            g.Clear(App.CurrentTheme.BackColor)
            If audioData Is Nothing OrElse audioData.Length = 0 Then Exit Sub
            Dim maxHeight = Height
            Dim barCount As Integer
            Dim gain As Single
            Dim showPeaks As Boolean
            Dim peakThickness As Integer
            If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.RainbowBarAllowMiniMode Then
                ' Mini Mode defaults
                barCount = Math.Min(16, App.Settings.Visualizers.RainbowBarCount)   ' fewer bars
                gain = App.Settings.Visualizers.RainbowBarGain * 0.8F               ' slightly reduced gain
                showPeaks = False                                          ' peaks look messy in tiny mode
                peakThickness = 2                                          ' if peaks enabled later
            Else
                ' Full mode
                barCount = App.Settings.Visualizers.RainbowBarCount
                gain = App.Settings.Visualizers.RainbowBarGain
                showPeaks = App.Settings.Visualizers.RainbowBarShowPeaks
                peakThickness = App.Settings.Visualizers.RainbowBarPeakThickness
            End If
            Dim barWidth As Single = CSng(Width) / barCount

            ' Initialize smoothing buffer if needed
            If lastMagnitudes Is Nothing OrElse lastMagnitudes.Length <> barCount Then
                ReDim lastMagnitudes(barCount - 1)
            End If
            If peakValues Is Nothing OrElse peakValues.Length <> barCount Then
                ReDim peakValues(barCount - 1)
            End If
            If peakHold Is Nothing OrElse peakHold.Length <> barCount Then
                ReDim peakHold(barCount - 1)
            End If

            For i = 0 To barCount - 1
                Dim valueIdx = i * audioData.Length \ barCount
                Dim rawMagnitude = audioData(valueIdx)

                ' Apply gain and clamp
                Dim boosted = Math.Min(rawMagnitude * gain, 1.0F)

                ' Smooth with previous frame
                Dim smoothed = (lastMagnitudes(i) * 0.7F) + (boosted * 0.3F)
                lastMagnitudes(i) = smoothed

                ' Scale to height
                Dim barHeight = CInt(smoothed * maxHeight)
                Dim x = CInt(i * barWidth)
                Dim y = maxHeight - barHeight
                Dim width = CInt(barWidth) - 2

                ' Draw main bar
                Dim hue As Single = (CSng(i) / barCount * 360.0F + hueOffset) Mod 360.0F
                Dim rainbowColor As Color = ColorFromHSV(hue, 1.0F, 1.0F)
                Using brush As New SolidBrush(rainbowColor)
                    g.FillRectangle(brush, x, y, width, barHeight)
                End Using

                ' Peak bar logic
                If showPeaks Then
                    Dim currentPeak As Integer = CInt(smoothed * maxHeight)

                    If currentPeak > peakValues(i) Then
                        peakValues(i) = currentPeak
                        peakHold(i) = App.Settings.Visualizers.RainbowBarPeakHoldFrames
                    Else
                        If peakHold(i) > 0 Then
                            ' Still holding: decrement counter, keep peak stuck
                            peakHold(i) -= 1
                        Else
                            ' No hold left: start decaying
                            peakValues(i) = Math.Max(0, peakValues(i) - App.Settings.Visualizers.RainbowBarPeakDecaySpeed)
                        End If
                    End If

                    ' Only draw peak if above threshold
                    If peakValues(i) > App.Settings.Visualizers.RainbowBarPeakThreshold Then
                        Dim peakY As Integer = maxHeight - CInt(peakValues(i)) - 1
                        Dim thickness As Integer = peakThickness
                        Dim peakColor As Color = ColorFromHSV(hue, 1.0F, 1.0F)
                        Using peakbrush As New SolidBrush(peakColor)
                            g.FillRectangle(peakbrush, x, peakY, width, thickness)
                        End Using
                    End If
                End If

            Next

            ' Advance hue offset for next frame
            hueOffset = (hueOffset + App.Settings.Visualizers.RainbowBarHueCycleSpeed) Mod 360.0F
        End Sub

        ' Methods
        Private Function ColorFromHSV(hue As Double, saturation As Double, value As Double) As Color
            Dim hi As Integer = CInt(Math.Floor(hue / 60)) Mod 6
            Dim f As Double = hue / 60 - Math.Floor(hue / 60)

            Dim v As Double = value * 255
            Dim p As Double = v * (1 - saturation)
            Dim q As Double = v * (1 - f * saturation)
            Dim t As Double = v * (1 - (1 - f) * saturation)

            Select Case hi
                Case 0 : Return Color.FromArgb(255, CInt(v), CInt(t), CInt(p))
                Case 1 : Return Color.FromArgb(255, CInt(q), CInt(v), CInt(p))
                Case 2 : Return Color.FromArgb(255, CInt(p), CInt(v), CInt(t))
                Case 3 : Return Color.FromArgb(255, CInt(p), CInt(q), CInt(v))
                Case 4 : Return Color.FromArgb(255, CInt(t), CInt(p), CInt(v))
                Case Else : Return Color.FromArgb(255, CInt(v), CInt(p), CInt(q))
            End Select
        End Function

    End Class
    Private Class VisualizerClassicSpectrumAnalyzer
        Inherits UserControl
        Implements IVisualizer, ICircularVisualizerHint

        ' Timer and buffers
        Private ReadOnly updateTimer As Timer
        Private audioData() As Single
        Private rollingBuffer() As Single
        Private rollingIndex As Integer = 0

        ' FFT config
        Private ReadOnly fftSize As Integer = 1024    ' power of 2 (512/1024/2048)
        Private ReadOnly fftBins As Integer = fftSize \ 2

        ' Rendering buffers
        Private spectrumMagnitudes() As Single        ' per-bin magnitudes
        Private barMagnitudes() As Single             ' mapped to barCount
        Private lastBars() As Single                  ' smoothing
        Private peakValues() As Single
        Private peakHold() As Integer

        Public Sub New()
            DoubleBuffered = True
            updateTimer = New Timer With {.Interval = 33} ' ~30 FPS
            AddHandler updateTimer.Tick, AddressOf OnTick
        End Sub

        ' IVisualizer Implementation
        Public Overloads ReadOnly Property Name As String Implements IVisualizer.Name
            Get
                Return "Classic Spectrum Analyzer"
            End Get
        End Property
        Public ReadOnly Property DockedControl As Control Implements IVisualizer.DockedControl
            Get
                Return Me
            End Get
        End Property
        Public Sub Start() Implements IVisualizer.Start
            updateTimer.Start()
        End Sub
        Public Sub [Stop]() Implements IVisualizer.Stop
            updateTimer.Stop()
        End Sub
        Public Overloads Sub Update(data As Single()) Implements IVisualizer.Update
            If rollingBuffer Is Nothing OrElse rollingBuffer.Length <> fftSize Then
                ReDim rollingBuffer(fftSize - 1)
            End If

            For Each sample In data
                rollingBuffer(rollingIndex) = sample
                rollingIndex = (rollingIndex + 1) Mod fftSize
            Next

            ' Copy buffer to audioData for FFT
            audioData = CType(rollingBuffer.Clone(), Single())
        End Sub
        Public Overloads Sub UpdateWaveform(samples As Single()) Implements IVisualizer.UpdateWaveform
            ' Not Implemented
        End Sub
        Public Shadows Sub Resize(width As Integer, height As Integer) Implements IVisualizer.Resize
        End Sub

        'ICircularVisualizerHint Implementation
        Public ReadOnly Property MiniPlayerSafeScale As Single Implements ICircularVisualizerHint.MiniPlayerSafeScale
            Get
                Return 1.0F
            End Get
        End Property

        ' Handlers
        Private Sub OnTick(sender As Object, e As EventArgs)
            Invalidate()
        End Sub
        Protected Overrides Sub OnPaint(pe As PaintEventArgs)
            MyBase.OnPaint(pe)
            Dim g = pe.Graphics
            g.Clear(App.CurrentTheme.BackColor)
            If audioData Is Nothing OrElse audioData.Length < fftSize Then Exit Sub

            ' --- MiniMode vs FullMode configuration ---
            Dim barCount As Integer
            Dim gain As Single
            Dim smoothing As Single
            Dim showPeaks As Boolean
            Dim peakHoldFrames As Integer
            Dim peakDecay As Integer
            Dim peakThickness As Integer = 2

            If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.ClassicSpectrumAnalyzerAllowMiniMode Then
                ' MiniMode defaults (compact, calmer)
                barCount = Math.Min(24, App.Settings.Visualizers.ClassicSpectrumAnalyzerBarCount)
                gain = App.Settings.Visualizers.ClassicSpectrumAnalyzerGain * 0.8F
                smoothing = 0.5F
                showPeaks = False ' peaks can look noisy in tiny mode
                peakHoldFrames = App.Settings.Visualizers.ClassicSpectrumAnalyzerPeakHoldFrames
                peakDecay = App.Settings.Visualizers.ClassicSpectrumAnalyzerPeakDecay
            Else
                ' Full mode uses user settings
                barCount = App.Settings.Visualizers.ClassicSpectrumAnalyzerBarCount
                gain = App.Settings.Visualizers.ClassicSpectrumAnalyzerGain
                smoothing = App.Settings.Visualizers.ClassicSpectrumAnalyzerSmoothing
                showPeaks = App.Settings.Visualizers.ClassicSpectrumAnalyzerShowPeaks
                peakHoldFrames = App.Settings.Visualizers.ClassicSpectrumAnalyzerPeakHoldFrames
                peakDecay = App.Settings.Visualizers.ClassicSpectrumAnalyzerPeakDecay
            End If

            ' --- Ensure buffers ---
            If spectrumMagnitudes Is Nothing OrElse spectrumMagnitudes.Length <> fftBins Then
                ReDim spectrumMagnitudes(fftBins - 1)
            End If
            If barMagnitudes Is Nothing OrElse barMagnitudes.Length <> barCount Then
                ReDim barMagnitudes(barCount - 1)
                ReDim lastBars(barCount - 1)
                ReDim peakValues(barCount - 1)
                ReDim peakHold(barCount - 1)
            End If

            ' --- 1) Compute per-bin magnitudes from latest fftSize samples ---
            ComputeSpectrum(audioData, fftSize, spectrumMagnitudes)

            ' --- 2) Map bins -> bars (linear or logarithmic) ---
            Select Case App.Settings.Visualizers.ClassicSpectrumAnalyzerBandMappingMode
                Case App.ClassicSpectrumAnalyzerBandMappingModes.Linear
                    MapBinsToBarsLinear(spectrumMagnitudes, barMagnitudes)
                Case App.ClassicSpectrumAnalyzerBandMappingModes.Logarithmic
                    MapBinsToBarsLogarithmic(spectrumMagnitudes, barMagnitudes)
            End Select

            ' --- 3) Draw bars with smoothing, gain, peaks ---
            Dim barWidth As Single = CSng(Width) / barCount
            Dim maxHeight As Integer = Height

            For i = 0 To barCount - 1
                ' Gain + clamp
                Dim boosted As Single = Math.Min(barMagnitudes(i) * gain, 1.0F)

                ' Smooth
                Dim smoothed As Single = (lastBars(i) * smoothing) + (boosted * (1.0F - smoothing))
                lastBars(i) = smoothed

                ' Height
                Dim barHeight As Integer = CInt(smoothed * maxHeight)
                Dim x As Integer = CInt(i * barWidth)
                Dim y As Integer = maxHeight - barHeight
                Dim width As Integer = Math.Max(1, CInt(barWidth) - 2)

                ' Classic color
                Using brush As New SolidBrush(App.CurrentTheme.TextColor)
                    g.FillRectangle(brush, x, y, width, barHeight)
                End Using

                ' Peaks (optional)
                If showPeaks Then
                    Dim currentPeak As Integer = barHeight
                    If currentPeak > peakValues(i) Then
                        peakValues(i) = currentPeak
                        peakHold(i) = peakHoldFrames
                    Else
                        If peakHold(i) > 0 Then
                            peakHold(i) -= 1
                        Else
                            peakValues(i) = Math.Max(0, peakValues(i) - peakDecay)
                        End If
                    End If

                    If peakValues(i) > 2 Then
                        Dim peakY As Integer = maxHeight - CInt(peakValues(i)) - 1
                        Using pBrush As New SolidBrush(App.CurrentTheme.ButtonTextColor)
                            g.FillRectangle(pBrush, x, peakY, width, peakThickness)
                        End Using
                    End If
                End If
            Next
        End Sub

        ' Methods
        Private Sub ComputeSpectrum(samples() As Single, size As Integer, ByRef mags() As Single)
            ' Compute FFT magnitudes from time-domain samples
            ' Window the latest fftSize samples (Hann window)
            Dim startIdx As Integer = samples.Length - size
            If startIdx < 0 Then startIdx = 0

            Dim data(size - 1) As Complex
            For n = 0 To size - 1
                Dim s As Single = samples(startIdx + n)
                Dim w As Single = Hann(n, size)
                data(n).X = s * w   ' real
                data(n).Y = 0.0F    ' imag
            Next

            ' NAudio FFT: m = log2(size)
            Dim m As Integer = CInt(Math.Log(size, 2))
            FastFourierTransform.FFT(True, m, data)

            ' Convert complex bins to magnitudes (use first half: 0..Nyquist)
            Dim half As Integer = size \ 2
            For i = 0 To half - 1
                Dim re As Single = data(i).X
                Dim im As Single = data(i).Y
                Dim mag As Single = CSng(Math.Sqrt(re * re + im * im))

                ' Optional: compress dynamic range (log-ish)
                mags(i) = Compress(mag)
            Next
        End Sub
        Private Sub MapBinsToBarsLinear(bins() As Single, ByRef bars() As Single)
            ' Linear bin -> bar mapping (simple averaging)
            Dim barCount As Integer = bars.Length
            Dim binsPerBar As Double = bins.Length / CDbl(barCount)

            For b = 0 To barCount - 1
                Dim startBin As Integer = CInt(Math.Floor(b * binsPerBar))
                Dim endBin As Integer = CInt(Math.Floor((b + 1) * binsPerBar))
                If endBin <= startBin Then endBin = startBin + 1
                If endBin > bins.Length Then endBin = bins.Length

                Dim sum As Double = 0
                Dim count As Integer = endBin - startBin
                For i = startBin To endBin - 1
                    sum += bins(i)
                Next
                Dim avg As Single = CSng(sum / Math.Max(1, count))

                ' Normalize roughly into 0..1 (tune scaling here)
                bars(b) = Math.Min(avg * 3.0F, 1.0F)
            Next
        End Sub
        Private Sub MapBinsToBarsLogarithmic(bins() As Single, ByRef bars() As Single)
            Dim barCount As Integer = bars.Length
            Dim nyquist As Double = 22050.0 ' assuming 44.1 kHz sample rate
            Dim binResolution As Double = nyquist / bins.Length

            For b = 0 To barCount - 1
                ' Logarithmic frequency step: from ~20 Hz to Nyquist
                Dim fLow As Double = 20.0 * Math.Pow(nyquist / 20.0, b / CDbl(barCount))
                Dim fHigh As Double = 20.0 * Math.Pow(nyquist / 20.0, (b + 1) / CDbl(barCount))

                ' Convert frequencies to bin indices
                Dim startBin As Integer = CInt(Math.Floor(fLow / binResolution))
                Dim endBin As Integer = CInt(Math.Floor(fHigh / binResolution))
                If endBin <= startBin Then endBin = startBin + 1
                If endBin > bins.Length Then endBin = bins.Length

                ' Average magnitudes in this band
                Dim sum As Double = 0
                Dim count As Integer = endBin - startBin
                For i = startBin To endBin - 1
                    sum += bins(i)
                Next
                Dim avg As Single = CSng(sum / Math.Max(1, count))

                ' Normalize roughly into 0..1 (tune scaling here)
                bars(b) = Math.Min(avg * 3.0F, 1.0F)
            Next
        End Sub
        Private Function Hann(index As Integer, length As Integer) As Single
            ' Hann window: w[n] = 0.5 * (1 - cos(2πn / (N - 1))), for n = 0..N-1
            If length <= 1 Then Return 1.0F
            Dim ratio As Double = (2.0 * Math.PI * index) / (length - 1)
            Dim w As Double = 0.5 * (1.0 - Math.Cos(ratio))
            Return CSng(w)
        End Function
        Private Function Compress(x As Single) As Single
            ' Gentle compression to keep levels readable
            ' Map raw magnitude to a friendlier 0..1 curve (sqrt is simple and effective)
            Return CSng(Math.Sqrt(Math.Min(1.0F, Math.Max(0.0F, x))))
        End Function

    End Class
    Private Class VisualizerCircularSpectrum
        Inherits UserControl
        Implements IVisualizer, ICircularVisualizerHint

        ' Timer and buffers
        Private ReadOnly updateTimer As Timer
        Private audioData() As Single
        Private smoothedBins() As Single

        Public Sub New()
            DoubleBuffered = True
            updateTimer = New Timer With {.Interval = 33} ' ~30 FPS
            AddHandler updateTimer.Tick, AddressOf OnTick
        End Sub

        ' IVisualizer Implementation
        Public Overloads ReadOnly Property Name As String Implements IVisualizer.Name
            Get
                Return "Circular Spectrum"
            End Get
        End Property
        Public ReadOnly Property DockedControl As Control Implements IVisualizer.DockedControl
            Get
                Return Me
            End Get
        End Property
        Public Sub Start() Implements IVisualizer.Start
            updateTimer.Start()
        End Sub
        Public Sub [Stop]() Implements IVisualizer.Stop
            updateTimer.Stop()
        End Sub
        Public Overloads Sub Update(data As Single()) Implements IVisualizer.Update
            audioData = data
        End Sub
        Public Overloads Sub UpdateWaveform(samples As Single()) Implements IVisualizer.UpdateWaveform
            ' Not Implemented
        End Sub
        Public Shadows Sub Resize(width As Integer, height As Integer) Implements IVisualizer.Resize
        End Sub

        'ICircularVisualizerHint Implementation
        Public ReadOnly Property MiniPlayerSafeScale As Single Implements ICircularVisualizerHint.MiniPlayerSafeScale
            Get
                Return 1.0F
            End Get
        End Property

        ' Handlers
        Private Sub OnTick(sender As Object, e As EventArgs)
            Invalidate()
        End Sub
        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            e.Graphics.Clear(App.CurrentTheme.BackColor)

            ' Snapshot FFT bins
            Dim bins() As Single
            SyncLock Me
                If audioData Is Nothing OrElse audioData.Length < 2 Then Exit Sub
                bins = CType(audioData.Clone(), Single())
            End SyncLock

            ' --- MiniMode vs FullMode configuration ---
            Dim barCount As Integer = bins.Length \ 2
            Dim gain As Single
            Dim smoothing As Single
            Dim radiusFactor As Single
            Dim fillMode As Boolean
            Dim lineWidth As Single

            If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.CircularSpectrumAllowMiniMode Then
                ' MiniMode defaults (compact, readable)
                barCount = Math.Min(64, barCount) ' fewer spokes
                gain = App.Settings.Visualizers.CircularSpectrumGain * 0.7F
                smoothing = 0.6F
                radiusFactor = App.Settings.Visualizers.CircularSpectrumRadiusFactor * 0.8F
                fillMode = False ' filled mode looks messy when tiny
                lineWidth = Math.Max(1, App.Settings.Visualizers.CircularSpectrumLineWidth)
            Else
                ' Full mode uses user settings
                gain = App.Settings.Visualizers.CircularSpectrumGain
                smoothing = App.Settings.Visualizers.CircularSpectrumSmoothing
                radiusFactor = App.Settings.Visualizers.CircularSpectrumRadiusFactor
                fillMode = App.Settings.Visualizers.CircularSpectrumFill
                lineWidth = App.Settings.Visualizers.CircularSpectrumLineWidth
            End If

            If barCount < 2 Then Exit Sub

            ' Normalize magnitudes to 0–1
            Dim maxVal As Single = bins.Take(barCount).Max()
            If maxVal > 0 Then
                For i As Integer = 0 To barCount - 1
                    bins(i) /= maxVal
                Next
            End If

            ' Apply frequency weighting
            Dim sampleRate As Integer = 44100
            For i As Integer = 0 To barCount - 1
                Dim freq As Double = (i * sampleRate) / (2.0 * barCount)
                Dim weight As Single = 1.0F

                Select Case App.Settings.Visualizers.CircularSpectrumWeightingMode
                    Case App.CircularSpectrumWeightingModes.Balanced
                        If freq < 200 Then weight = 0.5F
                        If freq >= 200 AndAlso freq < 2000 Then weight = 1.0F
                        If freq >= 2000 AndAlso freq < 8000 Then weight = 1.0F
                        If freq >= 8000 Then weight = 0.7F

                    Case App.CircularSpectrumWeightingModes.BassHeavy
                        If freq < 200 Then weight = 1.2F
                        If freq >= 200 AndAlso freq < 2000 Then weight = 1.0F
                        If freq >= 2000 Then weight = 0.8F

                    Case App.CircularSpectrumWeightingModes.TrebleBright
                        If freq < 200 Then weight = 0.4F
                        If freq >= 2000 Then weight = 1.3F

                    Case App.CircularSpectrumWeightingModes.Raw
                        weight = 1.0F

                    Case App.CircularSpectrumWeightingModes.Warm
                        If freq < 200 Then weight = 1.1F
                        If freq >= 2000 Then weight = 0.8F

                    Case App.CircularSpectrumWeightingModes.VShape
                        If freq < 200 Then weight = 1.2F
                        If freq >= 500 AndAlso freq < 2000 Then weight = 0.8F
                        If freq >= 2000 Then weight = 1.2F

                    Case App.CircularSpectrumWeightingModes.MidFocus
                        If freq >= 500 AndAlso freq < 2000 Then weight = 1.3F
                        If freq < 200 OrElse freq >= 8000 Then weight = 0.6F
                End Select

                bins(i) *= weight
            Next

            ' Initialize smoothed buffer
            If smoothedBins Is Nothing OrElse smoothedBins.Length <> barCount Then
                ReDim smoothedBins(barCount - 1)
            End If

            ' Apply smoothing
            For i As Integer = 0 To barCount - 1
                smoothedBins(i) = (smoothing * bins(i)) + ((1 - smoothing) * smoothedBins(i))
            Next

            ' Geometry
            Dim cx As Single = Me.Width / 2.0F
            Dim cy As Single = Me.Height / 2.0F
            Dim radiusBase As Single = Math.Min(cx, cy) * radiusFactor
            Dim angleStep As Single = 360.0F / barCount

            Dim innerPoints As New List(Of PointF)
            Dim outerPoints As New List(Of PointF)

            For i As Integer = 0 To barCount - 1
                Dim angleRad As Single = CSng((i * angleStep) * Math.PI / 180.0F)
                Dim barLength As Single = CSng(Math.Log(1 + smoothedBins(i) * gain) * radiusBase)

                innerPoints.Add(New PointF(
                    CSng(cx + Math.Cos(angleRad) * radiusBase),
                    CSng(cy + Math.Sin(angleRad) * radiusBase)))

                outerPoints.Add(New PointF(
                    CSng(cx + Math.Cos(angleRad) * (radiusBase + barLength)),
                    CSng(cy + Math.Sin(angleRad) * (radiusBase + barLength))))
            Next

            ' Render
            e.Graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
            If fillMode Then
                Dim bandPoints As New List(Of PointF)(outerPoints)
                innerPoints.Reverse()
                bandPoints.AddRange(innerPoints)

                Using brush As New SolidBrush(App.CurrentTheme.TextColor)
                    e.Graphics.FillPolygon(brush, bandPoints.ToArray())
                End Using

                Using pen As New Pen(App.CurrentTheme.TextColor, lineWidth)
                    e.Graphics.DrawPolygon(pen, bandPoints.ToArray())
                End Using
            Else
                Using pen As New Pen(App.CurrentTheme.TextColor, lineWidth)
                    For i As Integer = 0 To barCount - 1
                        e.Graphics.DrawLine(pen, innerPoints(i), outerPoints(i))
                    Next
                End Using
            End If
        End Sub

    End Class
    Private Class VisualizerWaveform
        Inherits UserControl
        Implements IVisualizer, ICircularVisualizerHint

        ' Declarations
        Private ReadOnly updateTimer As Timer
        Private audioData() As Single

        ' Constructor
        Public Sub New()
            Me.DoubleBuffered = True
            updateTimer = New Timer With {.Interval = 33} ' ~30 FPS
            AddHandler updateTimer.Tick, AddressOf OnTick
        End Sub

        ' IVisualizer Implementation
        Public Overloads ReadOnly Property Name As String Implements IVisualizer.Name
            Get
                Return "Waveform"
            End Get
        End Property
        Public ReadOnly Property DockedControl As Control Implements IVisualizer.DockedControl
            Get
                Return Me
            End Get
        End Property
        Public Sub Start() Implements IVisualizer.Start
            updateTimer.Start()
        End Sub
        Public Sub [Stop]() Implements IVisualizer.Stop
            updateTimer.Stop()
        End Sub
        Public Overloads Sub Update(data As Single()) Implements IVisualizer.Update
            audioData = data
        End Sub
        Public Overloads Sub UpdateWaveform(samples As Single()) Implements IVisualizer.UpdateWaveform
            ' Not Implemented
        End Sub
        Public Shadows Sub Resize(width As Integer, height As Integer) Implements IVisualizer.Resize
        End Sub

        'ICircularVisualizerHint Implementation
        Public ReadOnly Property MiniPlayerSafeScale As Single Implements ICircularVisualizerHint.MiniPlayerSafeScale
            Get
                Return 1.0F
            End Get
        End Property

        ' Handlers
        Private Sub OnTick(sender As Object, e As EventArgs)
            Me.Invalidate()
        End Sub
        Protected Overrides Sub OnPaint(pe As PaintEventArgs)
            MyBase.OnPaint(pe)
            Dim g = pe.Graphics
            g.Clear(App.CurrentTheme.BackColor)
            If audioData Is Nothing OrElse audioData.Length = 0 Then Exit Sub

            ' --- MiniMode vs FullMode configuration ---
            Dim fillEnabled As Boolean
            Dim lineThickness As Single
            Dim verticalScale As Single
            Dim downsampleFactor As Integer
            Dim baselineOffset As Single

            If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.WaveformAllowMiniMode Then
                ' MiniMode defaults (cleaner, simpler, more readable)
                fillEnabled = False
                lineThickness = 1.0F
                verticalScale = 0.7F
                downsampleFactor = 2   ' half the points for clarity
                baselineOffset = 4.0F
            Else
                ' Full mode uses user settings
                fillEnabled = App.Settings.Visualizers.WaveformFill
                lineThickness = 2.0F
                verticalScale = 1.0F
                downsampleFactor = 1
                baselineOffset = 10.0F
            End If

            ' --- Downsample audio if needed ---
            Dim renderCount As Integer = audioData.Length \ downsampleFactor
            If renderCount < 2 Then Exit Sub

            Dim stepX As Single = CSng(Me.Width) / renderCount

            ' Vertical scaling
            Dim usableHeight As Single = Me.Height * verticalScale

            ' Baseline
            Dim baselineY As Single
            If fillEnabled Then
                baselineY = Me.Height
            Else
                baselineY = Me.Height - baselineOffset
            End If

            ' Find max sample for normalization
            Dim maxSample As Single = 0
            For Each s In audioData
                Dim a = Math.Abs(s)
                If a > maxSample Then maxSample = a
            Next
            If maxSample = 0 Then maxSample = 1

            Dim scale As Single = usableHeight / maxSample

            ' Build waveform points
            Dim pts(renderCount - 1) As PointF

            For i = 0 To renderCount - 1
                Dim sample = audioData(i * downsampleFactor) * scale
                Dim y = baselineY - sample
                pts(i) = New PointF(i * stepX, y)
            Next

            ' Fill mode (optional)
            If fillEnabled Then
                Dim poly(pts.Length + 1) As PointF
                Array.Copy(pts, poly, pts.Length)
                poly(pts.Length) = New PointF(pts(pts.Length - 1).X, baselineY)
                poly(pts.Length + 1) = New PointF(pts(0).X, baselineY)

                Using brush As New SolidBrush(Color.FromArgb(128, App.CurrentTheme.TextColor))
                    g.FillPolygon(brush, poly)
                End Using
            End If

            ' Draw waveform line
            Using pen As New Pen(App.CurrentTheme.TextColor, lineThickness)
                g.DrawLines(pen, pts)
            End Using
        End Sub

    End Class
    Private Class VisualizerOscilloscope
        Inherits UserControl
        Implements IVisualizer, ICircularVisualizerHint

        ' Declarations
        Private ReadOnly updateTimer As Timer

        Private waveform() As Single
        Private lastWaveform() As Single
        Private waveformRight() As Single
        Private lastWaveformRight() As Single
        Private glowBuffer As Bitmap
        Private glowGraphics As Graphics

        ' Constructor
        Public Sub New()
            Me.DoubleBuffered = True
            updateTimer = New Timer With {.Interval = 33} ' ~30 FPS
            AddHandler updateTimer.Tick, AddressOf OnTick
        End Sub

        ' IVisualizer Implementation
        Public Overloads ReadOnly Property Name As String Implements IVisualizer.Name
            Get
                Return "Oscilloscope"
            End Get
        End Property
        Public ReadOnly Property DockedControl As Control Implements IVisualizer.DockedControl
            Get
                Return Me
            End Get
        End Property
        Public Sub Start() Implements IVisualizer.Start
            updateTimer.Start()
        End Sub
        Public Sub [Stop]() Implements IVisualizer.Stop
            updateTimer.Stop()
        End Sub
        Public Overloads Sub Update(data As Single()) Implements IVisualizer.Update
            ' Not Implemented
        End Sub
        Public Sub UpdateWaveform(samples As Single()) Implements IVisualizer.UpdateWaveform
            UpdateWave(samples)
        End Sub
        Public Shadows Sub Resize(width As Integer, height As Integer) Implements IVisualizer.Resize
            ' Prevent invalid bitmap sizes
            If width <= 0 OrElse height <= 0 Then
                Exit Sub
            End If

            ' Recreate glow buffer
            If glowBuffer IsNot Nothing Then glowBuffer.Dispose()
            If glowGraphics IsNot Nothing Then glowGraphics.Dispose()

            glowBuffer = New Bitmap(width, height)
            glowGraphics = Graphics.FromImage(glowBuffer)
            glowGraphics.Clear(App.CurrentTheme.BackColor)
        End Sub

        'ICircularVisualizerHint Implementation
        Public ReadOnly Property MiniPlayerSafeScale As Single Implements ICircularVisualizerHint.MiniPlayerSafeScale
            Get
                Return 1.0F
            End Get
        End Property

        ' Handlers
        Private Sub OnTick(sender As Object, e As EventArgs)
            Me.Invalidate()
        End Sub
        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            ' Snapshot waveform once
            Dim localLeft() As Single
            Dim localRight() As Single = Nothing

            SyncLock Me
                If waveform Is Nothing OrElse waveform.Length < 2 Then
                    If glowBuffer IsNot Nothing AndAlso App.Settings.Visualizers.OscilloscopeEnableGlow AndAlso Not (Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.OscilloscopeAllowMiniMode) Then
                        Using fadeBrush As New SolidBrush(Color.FromArgb(App.Settings.Visualizers.OscilloscopeFadeAlpha, App.CurrentTheme.BackColor))
                            glowGraphics.FillRectangle(fadeBrush, Me.ClientRectangle)
                        End Using
                        e.Graphics.DrawImageUnscaled(glowBuffer, 0, 0)
                    Else
                        e.Graphics.Clear(App.CurrentTheme.BackColor)
                    End If
                    Exit Sub
                End If
                localLeft = CType(waveform.Clone(), Single())
                If App.Settings.Visualizers.OscilloscopeChannelMode = App.OscilloscopeChannelModes.StereoBoth AndAlso waveformRight IsNot Nothing Then
                    localRight = CType(waveformRight.Clone(), Single())
                End If
            End SyncLock

            ' --- MiniMode vs FullMode configuration ---
            Dim enableGlow As Boolean
            Dim lineWidth As Single
            Dim amplitudeScale As Single
            Dim downsample As Integer

            If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.OscilloscopeAllowMiniMode Then
                enableGlow = False
                lineWidth = Math.Max(2.0F, App.Settings.Visualizers.OscilloscopeLineWidth)
                amplitudeScale = 0.7F
                downsample = 2
            Else
                enableGlow = App.Settings.Visualizers.OscilloscopeEnableGlow
                lineWidth = App.Settings.Visualizers.OscilloscopeLineWidth
                amplitudeScale = 0.9F
                downsample = 1
            End If

            ' Downsample for MiniMode clarity
            Dim renderCount As Integer = localLeft.Length \ downsample
            If renderCount < 2 Then
                If glowBuffer IsNot Nothing AndAlso App.Settings.Visualizers.OscilloscopeEnableGlow AndAlso Not (Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.OscilloscopeAllowMiniMode) Then
                    Using fadeBrush As New SolidBrush(Color.FromArgb(App.Settings.Visualizers.OscilloscopeFadeAlpha, App.CurrentTheme.BackColor))
                        glowGraphics.FillRectangle(fadeBrush, Me.ClientRectangle)
                    End Using
                    e.Graphics.DrawImageUnscaled(glowBuffer, 0, 0)
                Else
                    e.Graphics.Clear(App.CurrentTheme.BackColor)
                End If
                Exit Sub
            End If

            Dim midY = Me.Height \ 2
            Dim stepX = Me.Width / CSng(renderCount - 1)

            ' --- NO GLOW MODE ---
            If Not enableGlow Then
                Dim g = e.Graphics
                g.Clear(App.CurrentTheme.BackColor)

                ' Left channel
                Using penLeft As New Pen(App.CurrentTheme.TextColor, lineWidth)
                    For i = 1 To renderCount - 1
                        Dim x1 = (i - 1) * stepX
                        Dim y1 = midY - (localLeft((i - 1) * downsample) * midY * amplitudeScale)
                        Dim x2 = i * stepX
                        Dim y2 = midY - (localLeft(i * downsample) * midY * amplitudeScale)
                        g.DrawLine(penLeft, x1, y1, x2, y2)
                    Next
                End Using

                ' Right channel (if stereo)
                If App.Settings.Visualizers.OscilloscopeChannelMode = App.OscilloscopeChannelModes.StereoBoth AndAlso localRight IsNot Nothing Then
                    Using penRight As New Pen(App.CurrentTheme.TextColor, lineWidth)
                        For i = 1 To renderCount - 1
                            Dim x1 = (i - 1) * stepX
                            Dim y1 = midY + (localRight((i - 1) * downsample) * midY * amplitudeScale)
                            Dim x2 = i * stepX
                            Dim y2 = midY + (localRight(i * downsample) * midY * amplitudeScale)
                            g.DrawLine(penRight, x1, y1, x2, y2)
                        Next
                    End Using
                End If

                Exit Sub
            End If

            ' --- GLOW MODE ---
            ' Ensure glow buffer matches control size
            If glowBuffer Is Nothing OrElse glowBuffer.Width <> Me.Width OrElse glowBuffer.Height <> Me.Height Then
                If glowBuffer IsNot Nothing Then glowBuffer.Dispose()
                If glowGraphics IsNot Nothing Then glowGraphics.Dispose()

                glowBuffer = New Bitmap(Me.Width, Me.Height)
                glowGraphics = Graphics.FromImage(glowBuffer)
                glowGraphics.Clear(App.CurrentTheme.BackColor)
            End If

            ' Fade previous frame
            Using fadeBrush As New SolidBrush(Color.FromArgb(App.Settings.Visualizers.OscilloscopeFadeAlpha, App.CurrentTheme.BackColor))
                glowGraphics.FillRectangle(fadeBrush, Me.ClientRectangle)
            End Using

            ' Draw left channel
            Using penLeft As New Pen(App.CurrentTheme.TextColor, lineWidth)
                For i = 1 To renderCount - 1
                    Dim x1 = (i - 1) * stepX
                    Dim y1 = midY - (localLeft((i - 1) * downsample) * midY * amplitudeScale)
                    Dim x2 = i * stepX
                    Dim y2 = midY - (localLeft(i * downsample) * midY * amplitudeScale)
                    glowGraphics.DrawLine(penLeft, x1, y1, x2, y2)
                Next
            End Using

            ' Draw right channel if stereo
            If App.Settings.Visualizers.OscilloscopeChannelMode = App.OscilloscopeChannelModes.StereoBoth AndAlso localRight IsNot Nothing Then
                Using penRight As New Pen(App.CurrentTheme.TextColor, lineWidth)
                    For i = 1 To renderCount - 1
                        Dim x1 = (i - 1) * stepX
                        Dim y1 = midY + (localRight((i - 1) * downsample) * midY * amplitudeScale)
                        Dim x2 = i * stepX
                        Dim y2 = midY + (localRight(i * downsample) * midY * amplitudeScale)
                        glowGraphics.DrawLine(penRight, x1, y1, x2, y2)
                    Next
                End Using
            End If

            ' Blit glow buffer
            e.Graphics.DrawImageUnscaled(glowBuffer, 0, 0)
        End Sub

        ' Methods
        Public Sub UpdateWave(samples() As Single)
            SyncLock Me
                Dim sampleCount = samples.Length \ 2

                ' Resize buffers if needed
                If waveform Is Nothing OrElse waveform.Length <> sampleCount Then
                    ReDim waveform(sampleCount - 1)
                    ReDim lastWaveform(sampleCount - 1)
                    ReDim waveformRight(sampleCount - 1)
                    ReDim lastWaveformRight(sampleCount - 1)
                End If

                For i = 0 To sampleCount - 1
                    Dim left = samples(i * 2)
                    Dim right = samples(i * 2 + 1)

                    Select Case App.Settings.Visualizers.OscilloscopeChannelMode
                        Case App.OscilloscopeChannelModes.Mono
                            Dim mixed = (left + right) / 2.0F
                            waveform(i) = Smooth(i, mixed)
                        Case App.OscilloscopeChannelModes.StereoLeft
                            waveform(i) = Smooth(i, left)
                        Case App.OscilloscopeChannelModes.StereoRight
                            waveform(i) = Smooth(i, right)
                        Case App.OscilloscopeChannelModes.StereoBoth
                            waveform(i) = Smooth(i, left)
                            waveformRight(i) = SmoothRight(i, right)
                    End Select
                Next
            End SyncLock
        End Sub
        Private Function Smooth(i As Integer, sample As Single) As Single
            Dim boosted = Math.Max(-1.0F, Math.Min(sample * App.Settings.Visualizers.OscilloscopeGain, 1.0F))
            Dim smoothed = (lastWaveform(i) * App.Settings.Visualizers.OscilloscopeSmoothing) + (boosted * (1.0F - App.Settings.Visualizers.OscilloscopeSmoothing))
            lastWaveform(i) = smoothed
            Return smoothed
        End Function
        Private Function SmoothRight(i As Integer, sample As Single) As Single
            Dim boosted = Math.Max(-1.0F, Math.Min(sample * App.Settings.Visualizers.OscilloscopeGain, 1.0F))
            Dim smoothed = (lastWaveformRight(i) * App.Settings.Visualizers.OscilloscopeSmoothing) + (boosted * (1.0F - App.Settings.Visualizers.OscilloscopeSmoothing))
            lastWaveformRight(i) = smoothed
            Return smoothed
        End Function

    End Class
    Private Class VisualizerFractalCloud
        Inherits UserControl
        Implements IVisualizer, ICircularVisualizerHint

        Private ReadOnly updateTimer As Timer
        Private audioData() As Single
        Private swirlAngle As Double = 0
        Private time As Double = 0
        Private smoothedLevel As Double = 0

        Public Overloads ReadOnly Property Name As String Implements IVisualizer.Name
            Get
                Return "Fractal Cloud"
            End Get
        End Property
        Public ReadOnly Property DockedControl As Control Implements IVisualizer.DockedControl
            Get
                Return Me
            End Get
        End Property

        Public Sub New()
            Me.DoubleBuffered = True
            updateTimer = New Timer With {.Interval = 16} '=60fps
            AddHandler updateTimer.Tick, AddressOf OnTick
        End Sub

        Public Sub Start() Implements IVisualizer.Start
            updateTimer.Start()
        End Sub
        Public Sub [Stop]() Implements IVisualizer.Stop
            updateTimer.Stop()
        End Sub
        Public Overloads Sub Update(data As Single()) Implements IVisualizer.Update
            audioData = data
        End Sub
        Public Overloads Sub UpdateWaveform(samples As Single()) Implements IVisualizer.UpdateWaveform
            ' Not Implemented
        End Sub
        Public Shadows Sub Resize(width As Integer, height As Integer) Implements IVisualizer.Resize
        End Sub

        'ICircularVisualizerHint Implementation
        Public ReadOnly Property MiniPlayerSafeScale As Single Implements ICircularVisualizerHint.MiniPlayerSafeScale
            Get
                Return 1.0F
            End Get
        End Property

        Private Sub OnTick(sender As Object, e As EventArgs)
            Me.Invalidate()
        End Sub
        Protected Overrides Sub OnPaint(pe As PaintEventArgs)
            MyBase.OnPaint(pe)
            Dim g = pe.Graphics
            Dim cx = Me.Width / 2
            Dim cy = Me.Height / 2

            ' --- MiniMode vs FullMode configuration ---
            Dim renderScale As Integer
            Dim swirlSpeedBase As Double
            Dim swirlSpeedAudio As Double
            Dim timeIncrement As Double
            Dim audioScale As Double

            If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.FractalCloudAllowMiniMode Then
                ' MiniMode defaults (cleaner, calmer, faster)
                renderScale = 4                       ' lower resolution for tiny mode
                swirlSpeedBase = App.Settings.Visualizers.FractalCloudSwirlSpeedBase * 0.6
                swirlSpeedAudio = App.Settings.Visualizers.FractalCloudSwirlSpeedAudioFactor * 0.5
                timeIncrement = App.Settings.Visualizers.FractalCloudTimeIncrement * 0.7
                audioScale = 0.6                       ' reduce bass/treble influence
            Else
                ' Full mode uses user settings
                renderScale = 3
                swirlSpeedBase = App.Settings.Visualizers.FractalCloudSwirlSpeedBase
                swirlSpeedAudio = App.Settings.Visualizers.FractalCloudSwirlSpeedAudioFactor
                timeIncrement = App.Settings.Visualizers.FractalCloudTimeIncrement
                audioScale = 1.0
            End If

            ' --- Audio reactivity ---
            Dim level As Double = 0
            Dim bass As Double = 0
            Dim treble As Double = 0

            If audioData IsNot Nothing AndAlso audioData.Length > 0 Then
                level = Math.Sqrt(audioData.Average(Function(s) s * s))
                bass = audioData.Take(audioData.Length \ 4).Average(Function(s) Math.Abs(s)) * audioScale
                treble = audioData.Skip(audioData.Length \ 2).Average(Function(s) Math.Abs(s)) * audioScale
            End If

            ' Smooth the level
            smoothedLevel = smoothedLevel * 0.9 + level * 0.1

            ' Swirl motion
            swirlAngle += swirlSpeedBase + smoothedLevel * swirlSpeedAudio
            time += timeIncrement

            If swirlAngle > 100000 Then swirlAngle = 0
            If time > 100000 Then time = 0

            ' --- Render to smaller buffer ---
            Dim renderW = Math.Max(1, Me.Width \ renderScale)
            Dim renderH = Math.Max(1, Me.Height \ renderScale)

            Using bmp As New Bitmap(renderW, renderH, Imaging.PixelFormat.Format32bppArgb)
                Dim rect = New Rectangle(0, 0, bmp.Width, bmp.Height)
                Dim bmpData = bmp.LockBits(rect, Imaging.ImageLockMode.WriteOnly, bmp.PixelFormat)
                Dim stride = bmpData.Stride
                Dim ptr = bmpData.Scan0
                Dim bytes = stride * bmp.Height
                Dim rgbValues(bytes - 1) As Byte

                ' Fill pixel buffer
                For y = 0 To bmp.Height - 1
                    For x = 0 To bmp.Width - 1
                        Dim fullX = x * Me.Width / renderW
                        Dim fullY = y * Me.Height / renderH
                        Dim dx = fullX - cx
                        Dim dy = fullY - cy

                        ' Swirl transform
                        Dim angle = Math.Atan2(dy, dx) + swirlAngle
                        Dim radius = Math.Sqrt(dx * dx + dy * dy)

                        ' Stable sine fields
                        Dim v1 = Math.Sin(radius * 0.02 + time)
                        Dim v2 = Math.Sin(angle * 3 + time * 0.5)
                        Dim v3 = Math.Sin((radius * 0.05 + angle * 2) + time * 0.3)

                        Dim v = v1 + v2 + v3
                        Dim n = (v + 3) / 6.0 ' normalize to 0–1

                        ' Palette
                        Dim hue As Double
                        Dim sat As Double = 1.0
                        Dim val As Double = n
                        Dim col As Color

                        Select Case App.Settings.Visualizers.FractalCloudPalette
                            Case App.FractalCloudPalettes.Normal
                                hue = (n * 360 + bass * 400 + treble * 200) Mod 360
                                col = ColorFromHSV(hue, sat, val)

                            Case App.FractalCloudPalettes.Firestorm
                                hue = 0 + (n * 60)
                                col = ColorFromHSV(hue, sat, val)

                            Case App.FractalCloudPalettes.Aurora
                                hue = 120 + (n * 120)
                                col = ColorFromHSV(hue, sat, val)

                            Case App.FractalCloudPalettes.CosmicRainbow
                                hue = (n * 360 + bass * 400 + treble * 200) Mod 360
                                sat = Math.Min(1.0, 0.5 + bass * 5)
                                val = Math.Min(1.0, n * (1.0 - treble * 0.5))
                                col = ColorFromHSV(hue, sat, val)

                            Case Else
                                hue = (n * 360 + bass * 400 + treble * 200) Mod 360
                                col = ColorFromHSV(hue, sat, val)
                        End Select

                        ' Write pixel
                        Dim offset = y * stride + x * 4
                        rgbValues(offset) = col.B
                        rgbValues(offset + 1) = col.G
                        rgbValues(offset + 2) = col.R
                        rgbValues(offset + 3) = col.A
                    Next
                Next

                Runtime.InteropServices.Marshal.Copy(rgbValues, 0, ptr, bytes)
                bmp.UnlockBits(bmpData)

                g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                g.DrawImage(bmp, 0, 0, Me.Width, Me.Height)
            End Using
        End Sub

        Private Function ColorFromHSV(hue As Double, saturation As Double, value As Double) As Color
            Dim hi As Integer = CInt(Math.Floor(hue / 60)) Mod 6
            Dim f As Double = hue / 60 - Math.Floor(hue / 60)

            Dim v As Double = value * 255
            Dim p As Double = v * (1 - saturation)
            Dim q As Double = v * (1 - f * saturation)
            Dim t As Double = v * (1 - (1 - f) * saturation)

            Select Case hi
                Case 0 : Return Color.FromArgb(255, CInt(v), CInt(t), CInt(p))
                Case 1 : Return Color.FromArgb(255, CInt(q), CInt(v), CInt(p))
                Case 2 : Return Color.FromArgb(255, CInt(p), CInt(v), CInt(t))
                Case 3 : Return Color.FromArgb(255, CInt(p), CInt(q), CInt(v))
                Case 4 : Return Color.FromArgb(255, CInt(t), CInt(p), CInt(v))
                Case Else : Return Color.FromArgb(255, CInt(v), CInt(p), CInt(q))
            End Select
        End Function

    End Class
    Private Class VisualizerFractalJulia
        Inherits UserControl
        Implements IVisualizer, ICircularVisualizerHint

        Private ReadOnly updateTimer As Timer
        Private audioData() As Single

        ' Constructor
        Public Sub New()
            DoubleBuffered = True
            updateTimer = New Timer With {.Interval = 33} ' ~30 FPS
            AddHandler updateTimer.Tick, AddressOf OnTick
        End Sub

        ' IVisualizer Implementation
        Public Overloads ReadOnly Property Name As String Implements IVisualizer.Name
            Get
                Return "Julia Fractal"
            End Get
        End Property
        Public ReadOnly Property DockedControl As Control Implements IVisualizer.DockedControl
            Get
                Return Me
            End Get
        End Property
        Public Sub Start() Implements IVisualizer.Start
            updateTimer.Start()
        End Sub
        Public Sub [Stop]() Implements IVisualizer.Stop
            updateTimer.Stop()
        End Sub
        Public Overloads Sub Update(data As Single()) Implements IVisualizer.Update
            audioData = data
        End Sub
        Public Overloads Sub UpdateWaveform(samples As Single()) Implements IVisualizer.UpdateWaveform
            ' Not Implemented
        End Sub
        Public Shadows Sub Resize(width As Integer, height As Integer) Implements IVisualizer.Resize
            ' Not Implemented
        End Sub

        'ICircularVisualizerHint Implementation
        Public ReadOnly Property MiniPlayerSafeScale As Single Implements ICircularVisualizerHint.MiniPlayerSafeScale
            Get
                Return 0.8F
            End Get
        End Property

        ' Handlers
        Private Sub OnTick(sender As Object, e As EventArgs)
            Invalidate()
        End Sub
        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            Dim bg = App.CurrentTheme.BackColor
            e.Graphics.Clear(bg)

            ' Bail if no audio
            If audioData Is Nothing OrElse audioData.Length = 0 Then Return

            ' --- MiniMode vs FullMode configuration ---
            Dim targetW As Integer
            Dim targetH As Integer
            Dim maxIterations As Integer
            Dim bassInfluence As Double
            Dim midInfluence As Double
            Dim colorIntensity As Double

            If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.JuliaFractalAllowMiniMode Then
                targetW = 320
                targetH = 180
                maxIterations = Math.Max(50, App.Settings.Visualizers.JuliaFractalMaxIterations \ 2)
                bassInfluence = App.Settings.Visualizers.JuliaFractalBassInfluence * 0.8
                midInfluence = App.Settings.Visualizers.JuliaFractalMidInfluence * 0.8
                colorIntensity = 0.7
            Else
                targetW = 640
                targetH = 360
                maxIterations = App.Settings.Visualizers.JuliaFractalMaxIterations
                bassInfluence = App.Settings.Visualizers.JuliaFractalBassInfluence
                midInfluence = App.Settings.Visualizers.JuliaFractalMidInfluence
                colorIntensity = 1.0
            End If

            Using bmp As New Bitmap(targetW, targetH, Imaging.PixelFormat.Format32bppArgb)
                Dim rect As New Rectangle(0, 0, bmp.Width, bmp.Height)
                Dim bmpData As Imaging.BitmapData = bmp.LockBits(rect, Imaging.ImageLockMode.WriteOnly, Imaging.PixelFormat.Format32bppArgb)

                Try
                    Dim stride As Integer = bmpData.Stride
                    Dim ptr As IntPtr = bmpData.Scan0
                    Dim bytes As Integer = stride * bmp.Height
                    Dim rgbValues(bytes - 1) As Byte

                    Dim bass As Double = If(audioData.Length > 2, audioData(2), 0) * colorIntensity
                    Dim mid As Double = If(audioData.Length > 10, audioData(10), 0) * colorIntensity
                    Dim treble As Double = If(audioData.Length > 30, audioData(30), 0) * colorIntensity

                    Dim cx As Double = App.Settings.Visualizers.JuliaFractalBaseCX + bass * bassInfluence
                    Dim cy As Double = App.Settings.Visualizers.JuliaFractalBaseCY + mid * midInfluence

                    For py As Integer = 0 To targetH - 1
                        Dim rowOffset As Integer = py * stride
                        For px As Integer = 0 To targetW - 1
                            Dim x As Double = 1.5 * (px - targetW / 2) / (0.5 * targetW)
                            Dim y As Double = (py - targetH / 2) / (0.5 * targetH)

                            Dim zx As Double = x
                            Dim zy As Double = y
                            Dim iter As Integer = 0

                            While zx * zx + zy * zy < 4 AndAlso iter < maxIterations
                                Dim tmp As Double = zx * zx - zy * zy + cx
                                zy = 2.0 * zx * zy + cy
                                zx = tmp
                                iter += 1
                            End While

                            Dim idx As Integer = rowOffset + (px * 4)

                            If iter >= maxIterations OrElse iter = 0 Then
                                ' Interior & non-active pixels match theme background (pink)
                                rgbValues(idx) = bg.B
                                rgbValues(idx + 1) = bg.G
                                rgbValues(idx + 2) = bg.R
                                rgbValues(idx + 3) = 255
                            Else
                                ' Blend fractal filaments with theme background so outside stays pink
                                Dim t As Double = Math.Min(1.0, iter / CDbl(Math.Max(1, maxIterations)))
                                Dim r As Double = (iter * 9 + treble * 255) Mod 255
                                Dim gCol As Double = (iter * 7 + treble * 128) Mod 255
                                Dim b As Double = (iter * 5 + treble * 64) Mod 255

                                rgbValues(idx) = CByte(bg.B * (1.0 - t) + b * t)
                                rgbValues(idx + 1) = CByte(bg.G * (1.0 - t) + gCol * t)
                                rgbValues(idx + 2) = CByte(bg.R * (1.0 - t) + r * t)
                                rgbValues(idx + 3) = 255
                            End If
                        Next
                    Next

                    Runtime.InteropServices.Marshal.Copy(rgbValues, 0, ptr, bytes)
                Finally
                    bmp.UnlockBits(bmpData)
                End Try

                e.Graphics.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                e.Graphics.DrawImage(bmp, New Rectangle(0, 0, ClientSize.Width, ClientSize.Height))
            End Using
        End Sub

    End Class
    Friend Class VisualizerHyperspaceTunnel
        Inherits UserControl
        Implements IVisualizer, ICircularVisualizerHint

        Private ReadOnly updateTimer As Timer
        Private audioData() As Single
        Private ReadOnly particles As List(Of Particle)
        Private ReadOnly rnd As New Random()
        Private swirlAngle As Double = 0.0

        Public Overloads ReadOnly Property Name As String Implements IVisualizer.Name
            Get
                Return "Hyperspace Tunnel"
            End Get
        End Property
        Public ReadOnly Property DockedControl As Control Implements IVisualizer.DockedControl
            Get
                Return Me
            End Get
        End Property

        Public Sub New()
            Me.DoubleBuffered = True
            updateTimer = New Timer With {.Interval = 33}
            AddHandler updateTimer.Tick, AddressOf OnTick
            particles = New List(Of Particle)()
            'Initialize particles
            SetParticleCount(App.Settings.Visualizers.HyperspaceTunnelParticleCount)
        End Sub

        Public Sub Start() Implements IVisualizer.Start
            updateTimer.Start()
        End Sub
        Public Sub [Stop]() Implements IVisualizer.Stop
            updateTimer.Stop()
        End Sub
        Public Overloads Sub Update(data As Single()) Implements IVisualizer.Update
            audioData = data
        End Sub
        Public Overloads Sub UpdateWaveform(samples As Single()) Implements IVisualizer.UpdateWaveform
            ' Not Implemented
        End Sub
        Public Shadows Sub Resize(width As Integer, height As Integer) Implements IVisualizer.Resize
        End Sub

        'ICircularVisualizerHint Implementation
        Public ReadOnly Property MiniPlayerSafeScale As Single Implements ICircularVisualizerHint.MiniPlayerSafeScale
            Get
                Return 1.0F
            End Get
        End Property

        Private Sub OnTick(sender As Object, e As EventArgs)
            Invalidate()
        End Sub
        Protected Overrides Sub OnPaint(pe As PaintEventArgs)
            MyBase.OnPaint(pe)
            Dim g = pe.Graphics
            g.Clear(App.CurrentTheme.BackColor)

            Dim cx = Width / 2
            Dim cy = Height / 2

            ' --- MiniMode vs FullMode configuration ---
            Dim swirlBase As Double
            Dim swirlAudio As Double
            Dim speedBase As Double
            Dim speedAudio As Double
            Dim lineThickness As Single
            Dim streakMultiplier As Double
            Dim particleLimit As Integer

            If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.HyperspaceTunnelAllowMiniMode Then
                ' MiniMode defaults (clean, readable, stable)
                swirlBase = App.Settings.Visualizers.HyperspaceTunnelSwirlSpeedBase * 0.6
                swirlAudio = App.Settings.Visualizers.HyperspaceTunnelSwirlSpeedAudioFactor * 0.5
                speedBase = App.Settings.Visualizers.HyperspaceTunnelParticleSpeedBase * 0.7
                speedAudio = App.Settings.Visualizers.HyperspaceTunnelParticleSpeedAudioFactor * 0.6
                lineThickness = 3.0F
                streakMultiplier = 1.2
                particleLimit = Math.Max(40, App.Settings.Visualizers.HyperspaceTunnelParticleCount \ 2)
            Else
                ' Full mode uses user settings
                swirlBase = App.Settings.Visualizers.HyperspaceTunnelSwirlSpeedBase
                swirlAudio = App.Settings.Visualizers.HyperspaceTunnelSwirlSpeedAudioFactor
                speedBase = App.Settings.Visualizers.HyperspaceTunnelParticleSpeedBase
                speedAudio = App.Settings.Visualizers.HyperspaceTunnelParticleSpeedAudioFactor
                lineThickness = 2.0F
                streakMultiplier = 2.0
                particleLimit = App.Settings.Visualizers.HyperspaceTunnelParticleCount
            End If

            ' Clamp particle count in MiniMode
            If particles.Count > particleLimit Then
                particles.RemoveRange(particleLimit, particles.Count - particleLimit)
            End If

            ' Audio level for reactivity
            Dim level As Double = 0
            If audioData IsNot Nothing AndAlso audioData.Length > 0 Then
                level = Math.Sqrt(audioData.Average(Function(s) s * s))
                level = Math.Min(level * 10, 1.0)
            End If

            ' Swirl angle increment
            swirlAngle += swirlBase + (level * swirlAudio)
            Dim cosA As Double = Math.Cos(swirlAngle)
            Dim sinA As Double = Math.Sin(swirlAngle)

            ' Draw particles
            For Each p In particles
                ' Speed toward viewer
                Dim speed = speedBase + level * speedAudio
                p.Z -= speed

                ' Rotate around Z axis
                Dim rx As Double = p.X * cosA - p.Y * sinA
                Dim ry As Double = p.X * sinA + p.Y * cosA

                ' Perspective projection
                Dim scale = (Width / 2) / p.Z
                Dim x = cx + rx * scale
                Dim y = cy + ry * scale

                ' Previous position for streak
                Dim prevZ = p.Z + speed * streakMultiplier
                Dim prevScale = (Width / 2) / prevZ
                Dim px = cx + rx * prevScale
                Dim py = cy + ry * prevScale

                ' Color
                Dim color = p.Color

                ' Draw only if visible
                If x >= 0 AndAlso x <= Width AndAlso y >= 0 AndAlso y <= Height AndAlso
           px >= 0 AndAlso px <= Width AndAlso py >= 0 AndAlso py <= Height Then

                    Using pen As New Pen(Color.FromArgb(200, color), lineThickness)
                        g.DrawLine(pen, CSng(px), CSng(py), CSng(x), CSng(y))
                    End Using
                End If

                ' Reset particle when it passes viewer
                If p.Z < 1 Then
                    p.X = (rnd.NextDouble() * 2 - 1) * 5
                    p.Y = (rnd.NextDouble() * 2 - 1) * 5
                    p.Z = rnd.Next(300, 2000)
                End If
            Next
        End Sub

        Private Shared Function ColorFromHSV(hue As Double, saturation As Double, value As Double) As Color
            Dim hi As Integer = CInt(Math.Floor(hue / 60)) Mod 6
            Dim f As Double = hue / 60 - Math.Floor(hue / 60)

            Dim v As Double = value * 255
            Dim p As Double = v * (1 - saturation)
            Dim q As Double = v * (1 - f * saturation)
            Dim t As Double = v * (1 - (1 - f) * saturation)

            Select Case hi
                Case 0 : Return Color.FromArgb(255, CInt(v), CInt(t), CInt(p))
                Case 1 : Return Color.FromArgb(255, CInt(q), CInt(v), CInt(p))
                Case 2 : Return Color.FromArgb(255, CInt(p), CInt(v), CInt(t))
                Case 3 : Return Color.FromArgb(255, CInt(p), CInt(q), CInt(v))
                Case 4 : Return Color.FromArgb(255, CInt(t), CInt(p), CInt(v))
                Case Else : Return Color.FromArgb(255, CInt(v), CInt(p), CInt(q))
            End Select
        End Function
        Public Sub SetParticleCount(count As Integer)
            particles.Clear()
            For i = 0 To count - 1
                particles.Add(New Particle(rnd))
            Next
        End Sub

        Private Class Particle
            Public X As Double
            Public Y As Double
            Public Z As Double
            Public Color As Color

            Public Sub New(rnd As Random)
                X = (rnd.NextDouble() * 2 - 1) * 5
                Y = (rnd.NextDouble() * 2 - 1) * 5
                Z = rnd.Next(300, 2000) ' start far away
                Dim hue = rnd.Next(0, 360)
                Color = ColorFromHSV(hue, 1, 1)
            End Sub

            Public Sub Update()
                Z -= 5 ' speed toward viewer
            End Sub
            Public Sub Reset(rnd As Random)
                X = (rnd.NextDouble() * 2 - 1) * 5
                Y = (rnd.NextDouble() * 2 - 1) * 5
                Z = rnd.Next(300, 2000) ' always recycle far away
                Dim hue = rnd.Next(0, 360)
                Color = ColorFromHSV(hue, 1, 1)
            End Sub

        End Class

    End Class
    Private Class VisualizerStarField
        Inherits UserControl
        Implements IVisualizer, ICircularVisualizerHint

        ' Declarations
        Private ReadOnly updateTimer As Timer
        Private audioData() As Single
        Private ReadOnly rnd As New Random()
        Private ReadOnly stars As New List(Of Star)
        Private Structure Star ' Star structure
            Public X As Double
            Public Y As Double
            Public Z As Double
            Public Size As Integer
            Public Color As Color
        End Structure

        ' Constructor
        Public Sub New()
            DoubleBuffered = True
            updateTimer = New Timer With {.Interval = 33} ' ~30 FPS
            AddHandler updateTimer.Tick, AddressOf OnTick
        End Sub

        ' IVisualizer Implementation
        Public Overloads ReadOnly Property Name As String Implements IVisualizer.Name
            Get
                Return "Star Field"
            End Get
        End Property
        Public ReadOnly Property DockedControl As Control Implements IVisualizer.DockedControl
            Get
                Return Me
            End Get
        End Property
        Public Sub Start() Implements IVisualizer.Start
            updateTimer.Start()
        End Sub
        Public Sub [Stop]() Implements IVisualizer.Stop
            updateTimer.Stop()
        End Sub
        Public Overloads Sub Update(data As Single()) Implements IVisualizer.Update
            audioData = data
        End Sub
        Public Overloads Sub UpdateWaveform(samples As Single()) Implements IVisualizer.UpdateWaveform
            ' Not Implemented
        End Sub
        Public Shadows Sub Resize(width As Integer, height As Integer) Implements IVisualizer.Resize
        End Sub

        'ICircularVisualizerHint Implementation
        Public ReadOnly Property MiniPlayerSafeScale As Single Implements ICircularVisualizerHint.MiniPlayerSafeScale
            Get
                Return 1.0F
            End Get
        End Property

        ' Handlers
        Private Sub OnTick(sender As Object, e As EventArgs)
            Invalidate()
        End Sub
        Protected Overrides Sub OnPaint(pe As PaintEventArgs)
            BackColor = Color.Black
            MyBase.OnPaint(pe)

            Dim g = pe.Graphics
            Dim cx = Width / 2
            Dim cy = Height / 2

            ' --- MiniMode vs FullMode configuration ---
            Dim speedBase As Double
            Dim speedAudio As Double
            Dim maxStarSize As Integer
            Dim particleLimit As Integer
            Dim perspectiveScale As Double
            Dim audioScale As Double

            If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.StarFieldAllowMiniMode Then
                ' MiniMode defaults (clean, readable, stable)
                speedBase = App.Settings.Visualizers.StarFieldBaseSpeed * 0.8
                speedAudio = App.Settings.Visualizers.StarFieldAudioSpeedFactor * 0.7
                maxStarSize = Math.Max(2, App.Settings.Visualizers.StarFieldMaxStarSize \ 2)
                particleLimit = Math.Max(40, App.Settings.Visualizers.StarFieldStarCount \ 4)
                perspectiveScale = 350.0
                audioScale = 0.5
            Else
                ' Full mode uses user settings
                speedBase = App.Settings.Visualizers.StarFieldBaseSpeed
                speedAudio = App.Settings.Visualizers.StarFieldAudioSpeedFactor
                maxStarSize = App.Settings.Visualizers.StarFieldMaxStarSize
                particleLimit = App.Settings.Visualizers.StarFieldStarCount
                perspectiveScale = 500.0
                audioScale = 1.0
            End If

            ' Clamp star count in MiniMode
            If stars.Count > particleLimit Then
                stars.RemoveRange(particleLimit, stars.Count - particleLimit)
            ElseIf stars.Count < particleLimit Then
                SetStarCount(particleLimit)
            End If

            ' Audio level for reactivity
            Dim level As Double = 0
            If audioData IsNot Nothing AndAlso audioData.Length > 0 Then
                level = Math.Sqrt(audioData.Average(Function(s) s * s)) * 10 * audioScale
            End If

            ' Update and draw stars
            For i = 0 To stars.Count - 1
                Dim s = stars(i)

                ' Movement speed
                Dim speed = speedBase + level * speedAudio
                s.Z -= speed

                ' Reset if too close
                If s.Z < 1 Then
                    s.X = (rnd.NextDouble() * 2 - 1) * Width / 2
                    s.Y = (rnd.NextDouble() * 2 - 1) * Height / 2
                    s.Z = rnd.Next(500, 1000)
                    s.Size = rnd.Next(1, 4)
                End If

                ' Perspective projection
                Dim scale = perspectiveScale / s.Z
                Dim x = cx + s.X * scale
                Dim y = cy + s.Y * scale
                Dim size = Math.Min(s.Size * scale, maxStarSize)

                ' Only draw if visible
                If x >= 0 AndAlso x <= Width AndAlso y >= 0 AndAlso y <= Height Then
                    Using brush As New SolidBrush(s.Color)
                        g.FillEllipse(brush, CSng(x), CSng(y), CSng(size), CSng(size))
                    End Using
                End If

                stars(i) = s
            Next
        End Sub

        ' Methods
        Public Sub SetStarCount(count As Integer)
            ' Clamp to safe range
            count = Math.Max(100, Math.Min(2000, count))

            ' Rebuild star list
            stars.Clear()
            For i = 0 To count - 1
                stars.Add(New Star With {
            .X = (rnd.NextDouble() * 2 - 1) * Width / 2,
            .Y = (rnd.NextDouble() * 2 - 1) * Height / 2,
            .Z = rnd.Next(500, 1000),
            .Size = rnd.Next(1, 4),
            .Color = Color.White})
            Next

        End Sub

    End Class
    Private Class VisualizerParticleNebula
        Inherits UserControl
        Implements IVisualizer, ICircularVisualizerHint

        Private ReadOnly updateTimer As Timer
        Private audioData() As Single
        Private ReadOnly particles As New List(Of Particle)
        Private ReadOnly rand As New Random()
        Private oldCenter As PointF

        Private Class Particle
            Public Property Position As PointF
            Public Property Velocity As PointF
            Public Property AngularVelocity As Single
            Public Property Size As Single
            Public Property Color As Color
            Public Property Life As Single ' 0–1, fades out
            Public Property Trail As New Queue(Of PointF)

            Public Sub Update()
                ' Apply angular drift
                Dim cosA As Single = CSng(Math.Cos(AngularVelocity))
                Dim sinA As Single = CSng(Math.Sin(AngularVelocity))

                Dim vx As Single = Velocity.X * cosA - Velocity.Y * sinA
                Dim vy As Single = Velocity.X * sinA + Velocity.Y * cosA
                Velocity = New PointF(vx, vy)

                ' Move particle
                Position = New PointF(Position.X + Velocity.X, Position.Y + Velocity.Y)

                ' Record trail
                Trail.Enqueue(Position)
                If Trail.Count > 10 Then
                    Trail.Dequeue()
                End If

                ' Fade life
                Life -= App.Settings.Visualizers.ParticleNebulaFadeRate
                If Life < 0 Then Life = 0
            End Sub

        End Class

        ' Constructor
        Public Sub New()
            DoubleBuffered = True
            updateTimer = New Timer With {.Interval = 33} ' ~30 FPS
            AddHandler updateTimer.Tick, AddressOf OnTick
        End Sub

        ' IVisualizer Implementation
        Public Overloads ReadOnly Property Name As String Implements IVisualizer.Name
            Get
                Return "Particle Nebula"
            End Get
        End Property
        Public ReadOnly Property DockedControl As Control Implements IVisualizer.DockedControl
            Get
                Return Me
            End Get
        End Property
        Public Sub Start() Implements IVisualizer.Start
            oldCenter = New PointF(CSng(Width / 2), CSng(Height / 2))
            updateTimer.Start()
        End Sub
        Public Sub [Stop]() Implements IVisualizer.Stop
            updateTimer.Stop()
        End Sub
        Public Overloads Sub Update(data As Single()) Implements IVisualizer.Update

            ' Apply logarithmic scaling to FFT magnitudes
            Dim scaled(data.Length - 1) As Single
            For i As Integer = 0 To data.Length - 1
                ' Avoid log(0) by adding 1
                scaled(i) = CSng(Math.Log(1 + data(i)) / Math.Log(2))
            Next

            audioData = scaled
        End Sub
        Public Overloads Sub UpdateWaveform(samples As Single()) Implements IVisualizer.UpdateWaveform
            ' Not Implemented
        End Sub
        Public Shadows Sub Resize(width As Integer, height As Integer) Implements IVisualizer.Resize
            Dim newCenter As New PointF(CSng(width / 2), CSng(height / 2))
            Dim dx As Single = newCenter.X - oldCenter.X
            Dim dy As Single = newCenter.Y - oldCenter.Y

            For Each p In particles
                p.Position = New PointF(p.Position.X + dx, p.Position.Y + dy)
            Next

            oldCenter = newCenter
        End Sub

        'ICircularVisualizerHint Implementation
        Public ReadOnly Property MiniPlayerSafeScale As Single Implements ICircularVisualizerHint.MiniPlayerSafeScale
            Get
                Return 1.0F
            End Get
        End Property

        ' Handlers
        Private Sub OnTick(sender As Object, e As EventArgs)
            Invalidate()
        End Sub
        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            MyBase.OnPaint(e)
            e.Graphics.Clear(App.CurrentTheme.BackColor)
            e.Graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias

            ' --- MiniMode vs FullMode configuration ---
            Dim maxParticles As Integer
            Dim bloomRadius As Integer
            Dim bloomIntensity As Single
            Dim trailAlpha As Single
            Dim trailFade As Boolean
            Dim sizeScale As Single
            Dim velocityScale As Single
            Dim swirlStrength As Single
            Dim fadeRate As Single

            Dim level As Double = 0
            If audioData IsNot Nothing AndAlso audioData.Length > 0 Then
                level = Math.Sqrt(audioData.Average(Function(s) s * s)) ' RMS
                level = Math.Min(level * 10, 1.0) ' scale + clamp
            End If

            If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.ParticleNebulaAllowMiniMode Then
                ' MiniMode defaults (calm, soft, readable)
                Dim baseCount As Integer = (Width * Height) \ 9000
                Dim audioBoost As Integer = CInt(level * 30)     ' RMS-based
                Dim density As Double = 0.75                     ' softer MiniMode look
                Dim aspect As Double = Width / Math.Max(1, Height)
                Dim aspectFactor As Double = If(aspect > 1.3, 1.0, 0.8)
                maxParticles = CInt(Math.Max(1000, (baseCount * density * aspectFactor) + audioBoost))
                bloomRadius = Math.Max(1, App.Settings.Visualizers.ParticleNebulaBloomRadius \ 2)
                bloomIntensity = App.Settings.Visualizers.ParticleNebulaBloomIntensity * 0.5F
                trailAlpha = App.Settings.Visualizers.ParticleNebulaTrailAlpha * 0.5F
                trailFade = True
                sizeScale = App.Settings.Visualizers.ParticleNebulaSizeScale * 0.7F '0.5F
                velocityScale = App.Settings.Visualizers.ParticleNebulaVelocityScale * 0.6F '0.4F
                swirlStrength = App.Settings.Visualizers.ParticleNebulaSwirlStrength * 0.7F '0.5F
                fadeRate = App.Settings.Visualizers.ParticleNebulaFadeRate * 0.9F '0.7F
            Else
                ' Full mode uses user settings
                maxParticles = Integer.MaxValue
                bloomRadius = App.Settings.Visualizers.ParticleNebulaBloomRadius
                bloomIntensity = App.Settings.Visualizers.ParticleNebulaBloomIntensity
                trailAlpha = App.Settings.Visualizers.ParticleNebulaTrailAlpha
                trailFade = App.Settings.Visualizers.ParticleNebulaFadeTrails
                sizeScale = App.Settings.Visualizers.ParticleNebulaSizeScale
                velocityScale = App.Settings.Visualizers.ParticleNebulaVelocityScale
                swirlStrength = App.Settings.Visualizers.ParticleNebulaSwirlStrength
                fadeRate = App.Settings.Visualizers.ParticleNebulaFadeRate
            End If

            ' Clamp particle count
            If particles.Count > maxParticles Then
                particles.RemoveRange(maxParticles, particles.Count - maxParticles)
            End If

            ' Spawn new particles
            SpawnParticlesMiniAware(sizeScale, velocityScale, swirlStrength, maxParticles)

            ' Update + draw particles
            For i As Integer = particles.Count - 1 To 0 Step -1
                Dim p = particles(i)

                ' Override fade rate in MiniMode
                p.Life -= fadeRate
                If p.Life < 0 Then p.Life = 0

                p.Update()

                If p.Life <= 0 Then
                    particles.RemoveAt(i)
                    Continue For
                End If

                ' Base alpha
                Dim alpha As Integer = CInt(p.Life * 255)

                ' Draw core
                Using brush As New SolidBrush(Color.FromArgb(alpha, p.Color))
                    e.Graphics.FillEllipse(brush,
                                   p.Position.X - p.Size / 2,
                                   p.Position.Y - p.Size / 2,
                                   p.Size, p.Size)
                End Using

                ' Bloom
                If App.Settings.Visualizers.ParticleNebulaShowBloom Then
                    For r As Integer = 1 To bloomRadius
                        Dim rawAlpha As Single = p.Life * 255 * bloomIntensity / r
                        Dim alphaBloom As Integer = Math.Min(255, Math.Max(0, CInt(rawAlpha)))
                        Dim sizeBloom As Single = p.Size + (r * 3)

                        Using bloomBrush As New SolidBrush(Color.FromArgb(alphaBloom, p.Color))
                            e.Graphics.FillEllipse(bloomBrush,
                                           p.Position.X - sizeBloom / 2,
                                           p.Position.Y - sizeBloom / 2,
                                           sizeBloom, sizeBloom)
                        End Using
                    Next
                End If

                ' Trails
                If App.Settings.Visualizers.ParticleNebulaShowTrails AndAlso p.Trail.Count > 1 Then
                    Dim trailPoints() As PointF = p.Trail.ToArray()

                    If trailFade Then
                        For t As Integer = 1 To trailPoints.Length - 1
                            Dim fadeFactor As Double = t / trailPoints.Length
                            Dim alphaTrail As Integer = CInt(p.Life * 255 * fadeFactor * trailAlpha)

                            Using segPen As New Pen(Color.FromArgb(alphaTrail, p.Color), p.Size / 2)
                                e.Graphics.DrawLine(segPen, trailPoints(t - 1), trailPoints(t))
                            End Using
                        Next
                    Else
                        Dim alphaTrail As Integer = CInt(p.Life * 255 * trailAlpha)
                        Using trailPen As New Pen(Color.FromArgb(alphaTrail, p.Color), p.Size / 2)
                            e.Graphics.DrawLines(trailPen, trailPoints)
                        End Using
                    End If
                End If
            Next
        End Sub

        ' Methods
        Private Sub SpawnParticlesMiniAware(sizeScale As Single, velocityScale As Single, swirlStrength As Single, maxParticles As Integer)
            If audioData Is Nothing OrElse audioData.Length < 2 Then Exit Sub
            If particles.Count >= maxParticles Then Exit Sub

            Dim barCount As Integer = audioData.Length \ 2
            Dim sampleRate As Integer = 44100

            For i As Integer = 0 To barCount - 1
                Dim freq As Double = (i * sampleRate) / (2.0 * barCount)
                Dim magnitude As Single = audioData(i) * GetFreqWeight(freq)
                Dim maxFreq As Double = sampleRate / 2.0

                ' MiniMode reduces spawn probability
                Dim spawnChance As Double = magnitude * App.Settings.Visualizers.ParticleNebulaSpawnMultiplier
                If Settings.VisualizerMiniMode AndAlso App.Settings.Visualizers.ParticleNebulaAllowMiniMode Then
                    spawnChance *= 0.7 '0.4
                End If

                If rand.NextDouble() < spawnChance Then
                    Dim angle As Double = rand.NextDouble() * 2 * Math.PI
                    Dim speed As Single = Math.Max(0.5F, magnitude * velocityScale)

                    Dim p As New Particle With {
                .Position = New PointF(CSng(Width / 2), CSng(Height / 2)),
                .Velocity = New PointF(CSng(Math.Cos(angle) * speed), CSng(Math.Sin(angle) * speed)),
                .AngularVelocity = CSng(((rand.NextDouble() - 0.5) + App.Settings.Visualizers.ParticleNebulaSwirlBias) * swirlStrength),
                .Size = CSng(1.5F + magnitude * sizeScale),
                .Color = GetColorForFrequency(freq, maxFreq),
                .Life = 1.0F
            }

                    particles.Add(p)
                End If
            Next
        End Sub
        Private Function GetFreqWeight(freq As Double) As Single
            ' Normalize 0–1
            Dim x As Double = freq / 20000.0

            ' Emphasize mids/highs with a gentle S-curve
            Dim weight As Double = 0.8 + (Math.Pow(x, 0.35) * 2.0)

            Return CSng(weight * App.Settings.Visualizers.ParticleNebulaHighFrequencyBoost)
        End Function
        Private Function GetColorForFrequency(freq As Double, maxFreq As Double) As Color
            If App.Settings.Visualizers.ParticleNebulaRainbowColors Then
                ' Map frequency to hue (0–360)
                Dim hue As Double = (freq / maxFreq) * 360.0
                Return ColorFromHSV(hue, 1.0, 1.0)
            Else
                ' Default cosmic gradient
                If freq < 200 Then
                    Return App.ParticleNebulaActivePalette.BassColor
                ElseIf freq < 2000 Then
                    Return App.ParticleNebulaActivePalette.MidColor
                Else
                    Return App.ParticleNebulaActivePalette.TrebleColor
                End If
            End If
        End Function
        Private Function ColorFromHSV(hue As Double, saturation As Double, value As Double) As Color
            Dim hi As Integer = CInt(Math.Floor(hue / 60)) Mod 6
            Dim f As Double = hue / 60 - Math.Floor(hue / 60)

            Dim v As Integer = CInt(value * 255)
            Dim p As Integer = CInt(v * (1 - saturation))
            Dim q As Integer = CInt(v * (1 - f * saturation))
            Dim t As Integer = CInt(v * (1 - (1 - f) * saturation))

            Select Case hi
                Case 0 : Return Color.FromArgb(255, v, t, p)
                Case 1 : Return Color.FromArgb(255, q, v, p)
                Case 2 : Return Color.FromArgb(255, p, v, t)
                Case 3 : Return Color.FromArgb(255, p, q, v)
                Case 4 : Return Color.FromArgb(255, t, p, v)
                Case Else : Return Color.FromArgb(255, v, p, q)
            End Select
        End Function

    End Class

    ' FORM EVENTS                    
    Protected Overrides Sub WndProc(ByRef m As System.Windows.Forms.Message)
        Dim handled As Boolean = False
        Try
            Select Case m.Msg
                Case WinAPI.WM_CLOSE
                    If Not _handledClose Then
                        _handledClose = True
                        App.ExitApp()
                    End If
                    handled = True
                    Return
                Case Skye.WinAPI.WM_HOTKEY
                    'Debug.Print("HOTKEY " + m.WParam.ToString + " PRESSED")
                    App.PerformHotKeyAction(m.WParam.ToInt32)
                Case WinAPI.WM_SYSCOMMAND
                    Dim cmd As Integer = m.WParam.ToInt32() And &HFFF0
                    If cmd = WinAPI.SC_MINIMIZE Then
                        ' CAPTURE REAL STATE BEFORE WINFORMS CHANGES IT
                        If WindowState = FormWindowState.Maximized OrElse WindowState = FormWindowState.Normal Then
                            _lastRealState = WindowState
                            'Debug.Print("Captured Real State (WndProc): " + _lastRealState.ToString)
                        End If
                        If App.Settings.ShowTrayIcon AndAlso App.Settings.MinimizeToTray Then
                            ' Close playlist menu if open
                            If CMPlaylist IsNot Nothing AndAlso CMPlaylist.Visible Then
                                WinAPI.PostMessage(CMPlaylist.Handle, WinAPI.WM_CLOSE, IntPtr.Zero, IntPtr.Zero)
                            End If
                            MinimizeToTray()
                            handled = True ' Prevents MyBase.WndProc from running in Finally
                            Return ' <-- CRITICAL: prevents ghost titlebar
                        End If
                    End If
                    If cmd = WinAPI.SC_RESTORE Then
                        ' Hand restore events (Alt+Tab, taskbar restore, wake up) directly to your tray restore handler
                        RestoreFromTray()
                        handled = True
                        Return
                    End If
                    If cmd = WinAPI.SC_CLOSE Then
                        _handledClose = True
                        App.ExitApp()
                        handled = True
                        Return
                    End If
                Case Skye.WinAPI.WM_ACTIVATE
                    Select Case m.WParam.ToInt32
                        Case 0
                            IsFocused = False
                            'Debug.Print("Player Lost Focus")
                            SetInactiveTitleBarColor()
                        Case 1, 2
                            IsFocused = True
                            'Debug.Print("Player Got Focus")
                            SetActiveTitleBarColor()
                    End Select
                Case Skye.WinAPI.WM_DWMCOLORIZATIONCOLORCHANGED
                    SetAccentColor()
                Case Skye.WinAPI.WM_SIZE
                    If (m.WParam.ToInt32 = 0 Or m.WParam.ToInt32 = 2) AndAlso Lyrics Then ShowMedia() 'called on restore or maximized to resize the Lyrics text.
                Case Skye.WinAPI.WM_GET_CUSTOM_DATA 'sends data upon request to SkyeVolume
                    Select Case PlayState
                        Case PlayStates.Playing
                            m.Result = New IntPtr(2)
                        Case PlayStates.Paused
                            m.Result = New IntPtr(1)
                        Case PlayStates.Stopped
                            m.Result = New IntPtr(0)
                        Case Else
                            m.Result = New IntPtr(9999)
                    End Select
                    handled = True
            End Select
        Catch ex As Exception
            Skye.Common.Log.Write("Player WndProc Handler Error" + Chr(13) + ex.ToString)
        Finally
            If Not handled Then MyBase.WndProc(m)
        End Try
    End Sub
    Private Sub Player_Load(sender As Object, e As EventArgs) Handles MyBase.Load

        ' Player Engine
        InitVLCPlayer()

        ' For Meters
        RestartMeterCapture()

        ' Volume
        AddHandler App.SystemVolumeChanged,
            Sub(v)
                ' 1. If active ducking is running, ALWAYS allow the ducked volume to show
                If App.VoiceAudioIsDucked Then
                    BtnVolume.VolumePercent = v
                    Exit Sub
                End If

                ' 2. When NOT ducked: If Windows reports 100%, but the button is currently boosted (>100%),
                '    ignore the 100% monitor tick so it doesn't strip the boost display (+10, +12, etc.)
                If v = 100 AndAlso BtnVolume.VolumePercent > 100 Then Exit Sub

                ' Otherwise update normally
                BtnVolume.VolumePercent = v
            End Sub
        AddHandler App.SystemMuteChanged,
            Sub(m)
                BtnVolume.IsMuted = m
            End Sub

        ' For Visualizers
        VisualizerHost = New VisualizerHostClass(Me, PanelVisualizer)
        VisualizerHost.Register(New VisualizerRainbowBar)
        VisualizerHost.Register(New VisualizerClassicSpectrumAnalyzer)
        VisualizerHost.Register(New VisualizerCircularSpectrum)
        VisualizerHost.Register(New VisualizerWaveform)
        VisualizerHost.Register(New VisualizerOscilloscope)
        VisualizerHost.Register(New VisualizerFractalCloud)
        VisualizerHost.Register(New VisualizerFractalJulia)
        VisualizerHost.Register(New VisualizerHyperspaceTunnel)
        VisualizerHost.Register(New VisualizerStarField)
        VisualizerHost.Register(New VisualizerParticleNebula)
        VisualizerHost.SetVisualizersMenu()
        App.Settings.Visualizer = VisualizerHost.CheckName(App.Settings.Visualizer)
        VisualizerEngine = New VisualizerAudioEngine(VisualizerHost)

        App.SetNIApp()

        ' Initialize Form
        Text = Application.Info.Title 'Set the form title
        PlaylistSearchTitle = TxtBoxPlaylistSearch.Text 'Default search title
        TrackBarPosition.Size = New Size(TrackBarPosition.Size.Width, 26)

        ' Initialize Listview
        IsLoadingPlaylistColumns = True
        Dim header As ColumnHeader
        header = New ColumnHeader With {
            .Name = "Title",
            .Text = "Title",
            .Width = 300}
        LVPlaylist.Columns.Add(header)
        LVPlaylist.EditableColumns.Add(False)
        header = New ColumnHeader With {
            .Name = "Path",
            .Text = "Path",
            .Width = 550}
        LVPlaylist.Columns.Add(header)
        LVPlaylist.EditableColumns.Add(False)
        header = New ColumnHeader With {
            .Name = "Rating",
            .Text = "Rating",
            .Width = 70,
            .TextAlign = HorizontalAlignment.Center}
        LVPlaylist.Columns.Add(header)
        LVPlaylist.EditableColumns.Add(False)
        header = New ColumnHeader With {
            .Name = "PlayCount",
            .Text = "Plays",
            .Width = 60,
            .TextAlign = HorizontalAlignment.Center}
        LVPlaylist.Columns.Add(header)
        LVPlaylist.EditableColumns.Add(False)
        header = New ColumnHeader With {
            .Name = "LastPlayed",
            .Text = "Last Played",
            .Width = 180}
        LVPlaylist.Columns.Add(header)
        LVPlaylist.EditableColumns.Add(False)
        header = New ColumnHeader With {
            .Name = "FirstPlayed",
            .Text = "First Played",
            .Width = 180}
        LVPlaylist.Columns.Add(header)
        LVPlaylist.EditableColumns.Add(False)
        header = New ColumnHeader With {
            .Name = "Added",
            .Text = "Added",
            .Width = 180}
        LVPlaylist.Columns.Add(header)
        LVPlaylist.EditableColumns.Add(False)
        header = Nothing

        ' Set ToolTips
        TipPlayerEX = New Skye.UI.ToolTipEX With {
            .Font = App.TipFont,
            .ShadowAlpha = 0,
            .ShadowThickness = 0,
            .FadeInRate = 25,
            .FadeOutRate = 25,
            .ShowDelay = 500,
            .HideDelay = 500
        }
        TipPlayerEX.SetText(BtnPlay, "Play / Pause")
        TipPlayerEX.SetText(BtnStop, "Stop Playing")
        TipPlayerEX.SetText(BtnReverse, "Skip Backward")
        TipPlayerEX.SetText(BtnForward, "Skip Forward")
        TipPlayerEX.SetText(LblDuration, "Song Duration")
        TipPlayerEX.SetText(CoBoxPlaylists, "Select Playlist")
        SetTipPlayer()
        TipCMPlaylist = New Skye.UI.ToolTipEX(components) With {
            .BackColor = App.CurrentTheme.BackColor,
            .ForeColor = App.CurrentTheme.TextColor,
            .BorderColor = App.CurrentTheme.ButtonBackColor,
            .Font = App.TipFont,
            .ShadowAlpha = 0,
            .ShadowThickness = 0,
            .FadeInRate = 25,
            .FadeOutRate = 25,
            .HideDelay = 5000,
            .ShowDelay = 250
        }
        App.HookTSItemsForCMTooltip(CMPlaylist, TipCMPlaylist)
        TipLV = New Skye.UI.ToolTipEX(components) With {
            .BackColor = App.CurrentTheme.BackColor,
            .ForeColor = App.CurrentTheme.TextColor,
            .BorderColor = App.CurrentTheme.ButtonBackColor,
            .Font = App.TipFont,
            .ShadowAlpha = 0,
            .ShadowThickness = 0,
            .FadeInRate = 25,
            .FadeOutRate = 25,
            .HideDelay = 5000,
            .ShowDelay = 250
        }
        HookPlaylistListViewColumnTooltip(LVPlaylist, TipLV)

        ' More Form Initialization
        SetAccentColor()
        SetTheme()
        App.ThemeMenu(MenuPlayer)
        App.ThemeMenu(CMPlaylist)
        App.ThemeMenu(CMRatings)
        CurrentPlaylist = App.Settings.Playlists(0)
        LoadPlaylist()
        ClearPlaylistTitles()
        SetPlaylistColumns()
        SetPlaylistSortState()
        IsLoadingPlaylistColumns = False
        ShowPlayMode()

        ' Playlists ComboBox
        RemoveHandler CoBoxPlaylists.SelectedIndexChanged, AddressOf CoBoxPlaylists_SelectedIndexChanged
        CoBoxPlaylists.DataSource = App.Settings.Playlists
        CoBoxPlaylists.SelectedItem = CurrentPlaylist
        AddHandler CoBoxPlaylists.SelectedIndexChanged, AddressOf CoBoxPlaylists_SelectedIndexChanged

        ' Place the window where it was last time
#If DEBUG Then
        'If App.SaveWindowMetrics AndAlso App.PlayerSize.Height >= 0 Then Me.Size = App.PlayerSize
        'If App.SaveWindowMetrics AndAlso App.PlayerLocation.Y >= 0 Then Me.Location = App.PlayerLocation
#Else
        If App.Settings.SaveWindowMetrics AndAlso App.Settings.PlayerSize.Height >= 0 Then Me.Size = App.Settings.PlayerSize
        If App.Settings.SaveWindowMetrics AndAlso App.Settings.PlayerLocation.Y >= 0 Then Me.Location = App.Settings.PlayerLocation
#End If

        ' Disable Mouse Wheel support for TrackBar
        AddHandler TrackBarPosition.MouseWheel, AddressOf TrackBarPosition_MouseWheel

        ' Now Playing Handler
        AddHandler NowPlaying.Changed, AddressOf OnNowPlayingChanged

        '  Live Audio Server Handler
        AddHandler LiveAudioServer.StreamingStatusChanged, AddressOf OnStreamingStatusEventReceived

    End Sub
    Private Sub Player_Shown(sender As Object, e As EventArgs) Handles MyBase.Shown
        TopMost = False

        If App.GetSimpleVersion() <> Settings.ChangeLogLastVersionShown Then
            Settings.ChangeLogLastVersionShown = App.GetSimpleVersion()
            App.Settings.Save()
            Me.BeginInvoke(Sub() App.ShowChangeLog(True))
        End If

        TimerPosition.Start()
        SetTimerMeter()
        TimerLyrics.Start()

        App.InitializeAppPostStartup()

        ' Attach VoiceEngine event listeners & Populate speech grammar with current playlist items
        InitializeVoice()

    End Sub
    Friend Sub WhenClosing()
        StopVoice()
        SavePlaylist()
        RemoveHandler LiveAudioServer.StreamingStatusChanged, AddressOf OnStreamingStatusEventReceived
        If VLCHook IsNot Nothing Then
            VLCHook.ReleaseHandle()
            RemoveHandler VLCHook.SingleClick, AddressOf VLCViewer_SingleClick
            RemoveHandler VLCHook.DoubleClick, AddressOf VLCViewer_DoubleClick
            RemoveHandler VLCHook.RightClick, AddressOf VLCViewer_RightClick
            VLCHook = Nothing
        End If
        If MeterAudioEngine IsNot Nothing Then
            MeterAudioEngine.Stop()
            RemoveHandler MeterAudioEngine.AudioDataProcessed, AddressOf OnMeterDataProcessed
            MeterAudioEngine.Dispose()
            MeterAudioEngine = Nothing
        End If
    End Sub
    Private Sub Player_KeyDown(sender As Object, e As KeyEventArgs) Handles MyBase.KeyDown, BtnReverse.KeyDown, BtnPlay.KeyDown, BtnForward.KeyDown, TrackBarPosition.KeyDown, BtnStop.KeyDown, BtnNext.KeyDown, BtnPrevious.KeyDown
        If Not TxtBoxPlaylistSearch.Focused And Not LVPlaylist.EditableColumns(0) Then
            If e.Alt Then
            ElseIf e.Control Then
                Select Case e.KeyCode
                    Case Keys.D
                        If e.Shift Then
                            e.SuppressKeyPress = True
                            App.ShowDevTools()
                        End If
                    Case Keys.Space
                        e.SuppressKeyPress = True
                        UserStopPlay()
                End Select
            ElseIf e.Shift Then
            Else
                Select Case e.KeyCode
                    Case Keys.Enter
                    Case Keys.Escape
                        If WindowState = FormWindowState.Maximized Then WindowState = FormWindowState.Normal
                    Case Keys.End
                    Case Keys.Up
                    Case Keys.Left
                        e.SuppressKeyPress = True
                        UpdatePosition(False, 10)
                    Case Keys.Right
                        e.SuppressKeyPress = True
                        UpdatePosition(True, 10)
                    Case Keys.Space
                        e.SuppressKeyPress = True
                        TogglePlay()
                    Case Keys.OemQuestion
                        e.SuppressKeyPress = True
                        ShowNowPlayingToast(PlaylistCurrentText)
                    Case Keys.PageUp
                    Case Keys.PageDown
                    Case Keys.Home
                    Case Keys.Delete
                    Case Keys.Insert
                    Case Keys.F, Keys.F11 'Fullscreen
                        e.SuppressKeyPress = True
                        FullScreen = Not FullScreen
                    Case Keys.M
                        e.SuppressKeyPress = True
                        App.SetSystemMute(Not App.CurrentMute)
                    Case Keys.N
                        e.SuppressKeyPress = True
                        PlayNext()
                    Case Keys.B
                        e.SuppressKeyPress = True
                        PlayPrevious()
                    Case Keys.L
                        e.SuppressKeyPress = True
                        App.ShowLibrary()
                    Case Keys.D
                        e.SuppressKeyPress = True
                        App.ShowDirectory()
                    Case Keys.V
                        e.SuppressKeyPress = True
                        ToggleVisualizer()
                    Case Keys.P
                        e.SuppressKeyPress = True
                        App.SetMiniPlayer()
                End Select
            End If
        End If
    End Sub
    Private Sub Player_DoubleClick(sender As Object, e As EventArgs) Handles MyBase.DoubleClick
        ToggleMaximized()
    End Sub
    Private Sub Player_SizeChanged(sender As Object, e As EventArgs) Handles MyBase.SizeChanged
        VideoSetSize()
    End Sub
    Private Sub Player_MouseDown(ByVal sender As Object, ByVal e As MouseEventArgs) Handles MyBase.MouseDown, MenuPlayer.MouseDown, LblPlaylistCount.MouseDown, LblDuration.MouseDown, DBEXLeft.MouseDown, DBEXRight.MouseDown
        Dim cSender As Control
        If e.Button = MouseButtons.Left AndAlso WindowState = FormWindowState.Normal Then
            mMove = True
            cSender = CType(sender, Control)
            If cSender Is Me Then
                mOffset = New Point(-e.X - SystemInformation.FrameBorderSize.Width - 4, -e.Y - SystemInformation.FrameBorderSize.Height - SystemInformation.CaptionHeight - 4)
            Else
                mOffset = New Point(-e.X - cSender.Left - SystemInformation.FrameBorderSize.Width - 4, -e.Y - cSender.Top - SystemInformation.FrameBorderSize.Height - SystemInformation.CaptionHeight - 4)
            End If
        End If
    End Sub
    Private Sub Player_MouseMove(ByVal sender As Object, ByVal e As MouseEventArgs) Handles MyBase.MouseMove, PicBoxAlbumArt.MouseMove, MenuPlayer.MouseMove, LblPlaylistCount.MouseMove, LblDuration.MouseMove, DBEXLeft.MouseMove, DBEXRight.MouseMove
        If mMove Then
            mPosition = MousePosition
            mPosition.Offset(mOffset.X, mOffset.Y)
            CheckMove(mPosition)
            Location = mPosition
        End If
    End Sub
    Private Sub Player_MouseUp(ByVal sender As Object, ByVal e As MouseEventArgs) Handles MyBase.MouseUp, PicBoxAlbumArt.MouseUp, MenuPlayer.MouseUp, LblPlaylistCount.MouseUp, LblDuration.MouseUp, DBEXLeft.MouseUp, DBEXRight.MouseUp
        mMove = False
    End Sub
    Private Sub Player_Move(ByVal sender As Object, ByVal e As EventArgs) Handles MyBase.Move
        If Visible AndAlso Me.WindowState = FormWindowState.Normal AndAlso Not mMove Then
            CheckMove(Location)
            App.Settings.PlayerLocation = Location
        End If
    End Sub
    Private Sub Player_Deactivate(sender As Object, e As EventArgs) Handles MyBase.Deactivate
        ResetTxtBoxPlaylistSearch()
        LVPlaylist.Select()
    End Sub
    Protected Overrides Sub OnResize(e As EventArgs)
        If Me.WindowState = FormWindowState.Minimized Then
            If App.Settings.ShowTrayIcon AndAlso App.Settings.MinimizeToTray Then
                ' Undo WinForms minimize BEFORE the shell sees it
                'Me.WindowState = FormWindowState.Normal
                MinimizeToTray()
                Return
            End If
        End If

        MyBase.OnResize(e)
    End Sub

    ' CONTROL EVENTS
    Private Sub VLCViewer_SingleClick(clientPoint As Point)
        FullScreen = Not FullScreen
    End Sub
    Private Sub VLCViewer_DoubleClick(clientPoint As Point)
        If Not FullScreen Then
            If Me.InvokeRequired Then
                Me.BeginInvoke(New MethodInvoker(AddressOf ToggleMaximized))
            Else
                ToggleMaximized()
            End If
        End If
    End Sub
    Private Sub VLCViewer_RightClick(clientPoint As Point)
        'Debug.Print("Show Context Menu")
    End Sub
    Private Sub LVPlaylist_DrawColumnHeader(sender As Object, e As DrawListViewColumnHeaderEventArgs) Handles LVPlaylist.DrawColumnHeader
        Static b As Rectangle
        'Draw Background
        b = e.Bounds
        Using br As Brush = New SolidBrush(App.CurrentTheme.BackColor)
            e.Graphics.FillRectangle(br, b)
        End Using
        'Draw Borders
        b.Width -= 1
        b.Height -= 1
        e.Graphics.DrawRectangle(SystemPens.ControlDarkDark, b)
        b.Width -= 1
        b.Height -= 1
        e.Graphics.DrawLine(SystemPens.ControlLightLight, b.X, b.Y, b.Right, b.Y)
        e.Graphics.DrawLine(SystemPens.ControlLightLight, b.X, b.Y, b.X, b.Bottom)
        e.Graphics.DrawLine(SystemPens.ControlDark, (b.X + 1), b.Bottom, b.Right, b.Bottom)
        e.Graphics.DrawLine(SystemPens.ControlDark, b.Right, (b.Y + 1), b.Right, b.Bottom)
        'Draw Text
        b = e.Bounds
        Dim width As Integer = TextRenderer.MeasureText(" ", App.CurrentTheme.SubBaseFont).Width
        b = Rectangle.Inflate(e.Bounds, -2, 0)
        If e.Header.TextAlign = HorizontalAlignment.Center Then
            TextRenderer.DrawText(e.Graphics, e.Header.Text, App.CurrentTheme.SubBaseFont, b, App.CurrentTheme.TextColor, TextFormatFlags.HorizontalCenter)
        Else
            TextRenderer.DrawText(e.Graphics, e.Header.Text, App.CurrentTheme.SubBaseFont, b, App.CurrentTheme.TextColor, TextFormatFlags.VerticalCenter)
        End If
    End Sub
    Private Sub LVPlaylist_DrawItem(sender As Object, e As DrawListViewItemEventArgs) Handles LVPlaylist.DrawItem
        If e.Item.Selected = False Then
            e.DrawDefault = True
        End If
    End Sub
    Private Sub LVPlaylist_DrawSubItem(sender As Object, e As DrawListViewSubItemEventArgs) Handles LVPlaylist.DrawSubItem
        Static b As Rectangle
        Static s As SizeF

        ' 1. Check Excluded state
        Dim isExcluded As Boolean = False
        If e.Item.SubItems("Excluded") IsNot Nothing Then
            Boolean.TryParse(e.Item.SubItems("Excluded").Text, isExcluded)
        End If

        ' 2. Determine base colors (35% color blend if Excluded)
        Dim baseTextColor As Color = App.CurrentTheme.TextColor
        Dim baseInvertedTextColor As Color = App.CurrentTheme.BackColor

        If isExcluded Then
            baseTextColor = BlendColors(App.CurrentTheme.TextColor, App.CurrentTheme.BackColor, 0.4)
            baseInvertedTextColor = BlendColors(App.CurrentTheme.BackColor, App.CurrentTheme.TextColor, 0.4)
        End If

        ' 3. Render Selected vs Unselected
        If e.Item.Selected = True Then
            ' Selected: All columns bold (or regular if Excluded)
            Dim selectedFont As Font = If(isExcluded, App.PlaylistRegularFont, App.PlaylistBoldFont)

            If e.ColumnIndex = LVPlaylist.Columns("Title").Index Then
                b = e.Bounds
                s = e.Graphics.MeasureString(e.SubItem.Text, selectedFont, e.Bounds.Size)
                If s.Width <= e.Bounds.Width Then b.Width = CInt(s.Width) + 4
                If b.Width > LVPlaylist.Columns(e.ColumnIndex).Width Then b.Width = LVPlaylist.Columns(e.ColumnIndex).Width

                Using fillBrush As New SolidBrush(App.CurrentTheme.TextColor)
                    e.Graphics.FillRectangle(fillBrush, b)
                End Using

                TextRenderer.DrawText(e.Graphics, App.GenerateEllipsis(e.Graphics, e.SubItem.Text, selectedFont, b.Width), selectedFont, New System.Drawing.Point(b.Left + 2, b.Top + 1), baseInvertedTextColor, TextFormatFlags.NoPrefix)
            ElseIf e.ColumnIndex = LVPlaylist.Columns("PlayCount").Index Or e.ColumnIndex = LVPlaylist.Columns("Rating").Index Then
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, selectedFont, e.Bounds, baseTextColor, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
            Else
                TextRenderer.DrawText(e.Graphics, App.GenerateEllipsis(e.Graphics, e.SubItem.Text, selectedFont, e.Bounds.Width), selectedFont, New System.Drawing.Point(e.Bounds.Left + 2, e.Bounds.Top + 1), baseTextColor, TextFormatFlags.NoPrefix)
            End If
        Else
            ' Unselected: Title is bold (unless Excluded), other columns are regular
            b = e.Bounds
            Using fillBrush As New SolidBrush(App.CurrentTheme.BackColor)
                e.Graphics.FillRectangle(fillBrush, b)
            End Using

            If e.ColumnIndex = LVPlaylist.Columns("Title").Index Then
                Dim unselectedTitleFont As Font = If(isExcluded, App.PlaylistRegularFont, App.PlaylistBoldFont)
                TextRenderer.DrawText(e.Graphics, App.GenerateEllipsis(e.Graphics, e.SubItem.Text, unselectedTitleFont, b.Width), unselectedTitleFont, New System.Drawing.Point(b.Left + 2, b.Top + 2), baseTextColor, TextFormatFlags.NoPrefix)
            ElseIf e.ColumnIndex = LVPlaylist.Columns("PlayCount").Index Or e.ColumnIndex = LVPlaylist.Columns("Rating").Index Then
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, App.PlaylistRegularFont, b, baseTextColor, TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
            Else
                TextRenderer.DrawText(e.Graphics, App.GenerateEllipsis(e.Graphics, e.SubItem.Text, App.PlaylistRegularFont, b.Width), App.PlaylistRegularFont, New System.Drawing.Point(b.Left + 2, b.Top + 2), baseTextColor, TextFormatFlags.NoPrefix)
            End If
        End If
    End Sub
    Private Sub LVPlaylist_ColumnReordered(sender As Object, e As ColumnReorderedEventArgs) Handles LVPlaylist.ColumnReordered
        ' Prevent column 0 from being moved
        If e.NewDisplayIndex = 0 Or e.OldDisplayIndex = 0 Then
            e.Cancel = True
            Exit Sub
        End If

        ' Column reorder is allowed → save new layout
        SavePlaylistColumns()

    End Sub
    Private Sub LVPlaylist_ColumnWidthChanged(sender As Object, e As ColumnWidthChangedEventArgs) Handles LVPlaylist.ColumnWidthChanged
        SavePlaylistColumns()
    End Sub
    Private Sub LVPlaylist_KeyDown(sender As Object, e As KeyEventArgs) Handles LVPlaylist.KeyDown
        If e.Alt Then
        ElseIf e.Control Then
            Select Case e.KeyCode
            End Select
        ElseIf e.Shift Then
            Select Case e.KeyCode
            End Select
        Else
            Select Case e.KeyCode
                Case Keys.Enter
                    Select Case App.Settings.PlaylistDefaultAction
                        Case App.PlaylistActions.Play
                            PlayFromPlaylist()
                        Case App.PlaylistActions.Queue
                            QueueFromPlaylist()
                    End Select
                Case Keys.Escape
                Case Keys.End
                Case Keys.Up
                Case Keys.Down
                Case Keys.Left
                Case Keys.Right
                Case Keys.Space
                Case Keys.OemQuestion
                Case Keys.PageUp
                Case Keys.PageDown
                Case Keys.Home
                Case Keys.Delete : PlaylistRemoveItems()
                Case Keys.Insert
            End Select
        End If
    End Sub
    Private Sub LVPlaylist_ColumnClick(sender As Object, e As ColumnClickEventArgs) Handles LVPlaylist.ColumnClick
        If LVPlaylist.Items.Count = 0 Then
            ClearPlaylistTitles()
        Else
            Select Case e.Column
                Case LVPlaylist.Columns("Title").Index
                    PlaylistTitleSort = ClearPlaylistSorts(PlaylistTitleSort)
                    Select Case PlaylistTitleSort
                        Case SortOrder.Ascending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemStringComparer(e.Column, SortOrder.Descending)
                            PlaylistTitleSort = SortOrder.Descending
                            LVPlaylist.Columns(LVPlaylist.Columns("Title").Index).Text = "Title ▼"
                        Case SortOrder.None, SortOrder.Descending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemStringComparer(e.Column, SortOrder.Ascending)
                            PlaylistTitleSort = SortOrder.Ascending
                            LVPlaylist.Columns(LVPlaylist.Columns("Title").Index).Text = "Title ▲"
                    End Select
                    SavePlaylistSortState(e.Column, PlaylistTitleSort)
                Case LVPlaylist.Columns("Path").Index
                    PlaylistPathSort = ClearPlaylistSorts(PlaylistPathSort)
                    Select Case PlaylistPathSort
                        Case SortOrder.Ascending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemStringComparer(e.Column, SortOrder.Descending)
                            PlaylistPathSort = SortOrder.Descending
                            LVPlaylist.Columns(LVPlaylist.Columns("Path").Index).Text = "Path ▼"
                        Case SortOrder.None, SortOrder.Descending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemStringComparer(e.Column, SortOrder.Ascending)
                            PlaylistPathSort = SortOrder.Ascending
                            LVPlaylist.Columns(LVPlaylist.Columns("Path").Index).Text = "Path ▲"
                    End Select
                    SavePlaylistSortState(e.Column, PlaylistPathSort)
                Case LVPlaylist.Columns("Rating").Index
                    PlaylistRatingSort = ClearPlaylistSorts(PlaylistRatingSort)
                    Select Case PlaylistRatingSort
                        Case SortOrder.Ascending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemStringComparer(e.Column, SortOrder.Descending)
                            PlaylistRatingSort = SortOrder.Descending
                            LVPlaylist.Columns(LVPlaylist.Columns("Rating").Index).Text = "Rating ▼"
                        Case SortOrder.None, SortOrder.Descending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemStringComparer(e.Column, SortOrder.Ascending)
                            PlaylistRatingSort = SortOrder.Ascending
                            LVPlaylist.Columns(LVPlaylist.Columns("Rating").Index).Text = "Rating ▲"
                    End Select
                    SavePlaylistSortState(e.Column, PlaylistRatingSort)
                Case LVPlaylist.Columns("PlayCount").Index
                    PlaylistPlayCountSort = ClearPlaylistSorts(PlaylistPlayCountSort)
                    Select Case PlaylistPlayCountSort
                        Case SortOrder.Ascending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemNumberComparer(e.Column, SortOrder.Descending)
                            PlaylistPlayCountSort = SortOrder.Descending
                            LVPlaylist.Columns(LVPlaylist.Columns("PlayCount").Index).Text = "Plays ▼"
                        Case SortOrder.None, SortOrder.Descending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemNumberComparer(e.Column, SortOrder.Ascending)
                            PlaylistPlayCountSort = SortOrder.Ascending
                            LVPlaylist.Columns(LVPlaylist.Columns("PlayCount").Index).Text = "Plays ▲"
                    End Select
                    SavePlaylistSortState(e.Column, PlaylistPlayCountSort)
                Case LVPlaylist.Columns("LastPlayed").Index
                    PlaylistLastPlayedSort = ClearPlaylistSorts(PlaylistLastPlayedSort)
                    Select Case PlaylistLastPlayedSort
                        Case SortOrder.Ascending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemDateComparer(e.Column, SortOrder.Descending)
                            PlaylistLastPlayedSort = SortOrder.Descending
                            LVPlaylist.Columns(LVPlaylist.Columns("LastPlayed").Index).Text = "Last Played ▼"
                        Case SortOrder.None, SortOrder.Descending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemDateComparer(e.Column, SortOrder.Ascending)
                            PlaylistLastPlayedSort = SortOrder.Ascending
                            LVPlaylist.Columns(LVPlaylist.Columns("LastPlayed").Index).Text = "Last Played ▲"
                    End Select
                    SavePlaylistSortState(e.Column, PlaylistLastPlayedSort)
                Case LVPlaylist.Columns("FirstPlayed").Index
                    PlaylistFirstPlayedSort = ClearPlaylistSorts(PlaylistFirstPlayedSort)
                    Select Case PlaylistFirstPlayedSort
                        Case SortOrder.Ascending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemDateComparer(e.Column, SortOrder.Descending)
                            PlaylistFirstPlayedSort = SortOrder.Descending
                            LVPlaylist.Columns(LVPlaylist.Columns("FirstPlayed").Index).Text = "First Played ▼"
                        Case SortOrder.None, SortOrder.Descending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemDateComparer(e.Column, SortOrder.Ascending)
                            PlaylistFirstPlayedSort = SortOrder.Ascending
                            LVPlaylist.Columns(LVPlaylist.Columns("FirstPlayed").Index).Text = "First Played ▲"
                    End Select
                    SavePlaylistSortState(e.Column, PlaylistFirstPlayedSort)
                Case LVPlaylist.Columns("Added").Index
                    PlaylistAddedSort = ClearPlaylistSorts(PlaylistAddedSort)
                    Select Case PlaylistAddedSort
                        Case SortOrder.Ascending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemDateComparer(e.Column, SortOrder.Descending)
                            PlaylistAddedSort = SortOrder.Descending
                            LVPlaylist.Columns(LVPlaylist.Columns("Added").Index).Text = "Added ▼"
                        Case SortOrder.None, SortOrder.Descending
                            LVPlaylist.ListViewItemSorter = New App.ListViewItemDateComparer(e.Column, SortOrder.Ascending)
                            PlaylistAddedSort = SortOrder.Ascending
                            LVPlaylist.Columns(LVPlaylist.Columns("Added").Index).Text = "Added ▲"
                    End Select
                    SavePlaylistSortState(e.Column, PlaylistAddedSort)
            End Select
            RaiseEvent PlaylistChanged()
        End If
    End Sub
    Private Sub LVPlaylist_DoubleClick(sender As Object, e As EventArgs) Handles LVPlaylist.DoubleClick
        Select Case App.Settings.PlaylistDefaultAction
            Case App.PlaylistActions.Play
                PlayFromPlaylist()
            Case App.PlaylistActions.Queue
                QueueFromPlaylist()
        End Select
    End Sub
    Private Sub LVPlaylist_MouseDown(sender As Object, e As MouseEventArgs) Handles LVPlaylist.MouseDown
        If e.Clicks = 1 Then PlaylistItemMove = LVPlaylist.GetItemAt(e.X, e.Y)
    End Sub
    Private Sub LVPlaylist_MouseMove(sender As Object, e As MouseEventArgs) Handles LVPlaylist.MouseMove
        If PlaylistItemMove IsNot Nothing Then
            Cursor = Cursors.Hand
            Dim lastItemBottom = Math.Min(e.Y, LVPlaylist.Items(LVPlaylist.Items.Count - 1).GetBounds(ItemBoundsPortion.Entire).Bottom - 1)
            Dim itemover = LVPlaylist.GetItemAt(0, lastItemBottom)
            If itemover IsNot Nothing Then
                Dim rc = itemover.GetBounds(ItemBoundsPortion.Entire)
                If e.Y < rc.Top + rc.Height / 2 Then
                    LVPlaylist.LineBefore = itemover.Index
                    LVPlaylist.LineAfter = -1
                Else
                    LVPlaylist.LineBefore = -1
                    LVPlaylist.LineAfter = itemover.Index
                End If
                LVPlaylist.Invalidate()
            End If
        End If
    End Sub
    Private Sub LVPlaylist_MouseUp(sender As Object, e As MouseEventArgs) Handles LVPlaylist.MouseUp
        If PlaylistItemMove IsNot Nothing Then
            Dim lastItemBottom = Math.Min(e.Y, LVPlaylist.Items(LVPlaylist.Items.Count - 1).GetBounds(ItemBoundsPortion.Entire).Bottom - 1)
            Dim itemover = LVPlaylist.GetItemAt(0, lastItemBottom)
            If itemover IsNot Nothing And itemover IsNot PlaylistItemMove Then
                LVPlaylist.ListViewItemSorter = Nothing
                ClearPlaylistTitles()
                Dim insertbefore As Boolean
                Dim rc = itemover.GetBounds(ItemBoundsPortion.Entire)
                If e.Y < rc.Top + rc.Height / 2 Then
                    insertbefore = True
                Else
                    insertbefore = False
                End If
                LVPlaylist.Items.Remove(PlaylistItemMove)
                If Not PlaylistItemMove.Index = itemover.Index Then
                    If insertbefore Then
                        LVPlaylist.Items.Insert(itemover.Index, PlaylistItemMove)
                    Else
                        LVPlaylist.Items.Insert(itemover.Index + 1, PlaylistItemMove)
                    End If
                End If
                RaiseEvent PlaylistChanged()
            End If
            PlaylistItemMove = Nothing
        End If
        Cursor = Cursors.Default
        LVPlaylist.LineBefore = -1
        LVPlaylist.LineAfter = -1
        LVPlaylist.Invalidate()
    End Sub
    Private Sub LVPlaylist_DragEnter(sender As Object, e As DragEventArgs) Handles LVPlaylist.DragEnter
        Activate()
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then
            Dim filedrop = DirectCast(e.Data.GetData(DataFormats.FileDrop, True), String())
            Dim files As New List(Of String)
            For Each s In filedrop
                If Computer.FileSystem.FileExists(s) Then
                    Dim ext = IO.Path.GetExtension(s).TrimStart("."c).ToLower()
                    'Check if it's a known media or playlist format
                    Dim isMedia = App.ExtensionDictionary.ContainsKey("." & ext)
                    Dim isPlaylist = App.PlaylistIO.Formats.Any(Function(f) f.FileExtension.TrimStart("."c).ToLower() = ext)
                    If isMedia OrElse isPlaylist Then files.Add(s)
                End If
            Next
            If files.Count > 0 Then
                e.Effect = DragDropEffects.Link
            Else
                e.Effect = DragDropEffects.None
            End If
            files.Clear()
            files = Nothing
            filedrop = Nothing
        Else : e.Effect = DragDropEffects.None
        End If
    End Sub
    Private Sub LVPlaylist_DragDrop(sender As Object, e As DragEventArgs) Handles LVPlaylist.DragDrop
        If e.Effect = DragDropEffects.Link Then
            Dim filedrop = DirectCast(e.Data.GetData(DataFormats.FileDrop, True), String())
            Dim mediafiles As New List(Of String)
            Dim playlistfiles As New List(Of String)
            For Each s In filedrop
                If Computer.FileSystem.FileExists(s) Then
                    Dim ext = IO.Path.GetExtension(s).ToLower()

                    'Check if it's a known media or playlist format
                    Dim isMedia = App.ExtensionDictionary.ContainsKey(ext)
                    If isMedia Then mediafiles.Add(s)
                    Dim isPlaylist = App.PlaylistIO.Formats.Any(Function(f) "." & f.FileExtension.TrimStart("."c).ToLower() = ext)
                    If isPlaylist Then playlistfiles.Add(s)
                    Debug.Print("LVPlaylist_DragDrop: Media Files (" & mediafiles.Count.ToString & "), Playlist Files (" & playlistfiles.Count.ToString & ")")
                End If
            Next
            If mediafiles.Count > 0 Then
                Skye.Common.Log.Write("Player Drag&Drop Media Performed (" + mediafiles.Count.ToString + " " + IIf(mediafiles.Count = 1, "File", "Files").ToString + ")")
                Dim lvi As ListViewItem
                Dim clientpoint = LVPlaylist.PointToClient(New System.Drawing.Point(e.X, e.Y))
                Dim itemover = LVPlaylist.GetItemAt(clientpoint.X, clientpoint.Y)
                For x = 0 To mediafiles.Count - 1
                    If LVPlaylist.Items.Count = 0 Then
                        lvi = Nothing
                    Else
                        lvi = LVPlaylist.FindItemWithText(mediafiles(x), True, 0)
                    End If
                    If lvi Is Nothing Then
                        'Add new playlist entry
                        lvi = CreateListviewItem()
                        lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = App.FormatPlaylistTitle(mediafiles(x))
                        lvi.SubItems(LVPlaylist.Columns("Path").Index).Text = mediafiles(x)
                        App.AddToHistoryFromPlaylist(mediafiles(x))
                        GetHistory(lvi, mediafiles(x))
                        If itemover Is Nothing Then
                            LVPlaylist.Items.Add(lvi)
                        Else
                            LVPlaylist.ListViewItemSorter = Nothing
                            ClearPlaylistTitles()
                            LVPlaylist.Items.Insert(itemover.Index, lvi)
                        End If
                        SetPlaylistStatus()
                    Else
                        'Update playlist entry
                        lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = App.FormatPlaylistTitle(mediafiles(x))
                        LVPlaylist.Items.RemoveAt(lvi.Index)
                        If itemover Is Nothing Then
                            LVPlaylist.Items.Add(lvi)
                        Else
                            LVPlaylist.ListViewItemSorter = Nothing
                            ClearPlaylistTitles()
                            If itemover.Index >= 0 Then
                                LVPlaylist.Items.Insert(itemover.Index, lvi)
                            Else
                                LVPlaylist.Items.Add(lvi)
                            End If
                        End If
                    End If
                Next
                lvi = Nothing
                clientpoint = Nothing
                itemover = Nothing
            End If
            If playlistfiles.Count > 0 Then
                Skye.Common.Log.Write("Player Drag&Drop Playlist Performed (" + playlistfiles.Count.ToString + " " + IIf(playlistfiles.Count = 1, "File", "Files").ToString + ")")
                For Each file In playlistfiles
                    MergePlaylistFromFile(file)
                Next
            End If
        End If
    End Sub
    Private Sub LVPlaylist_SelectedIndexChanged(sender As Object, e As EventArgs) Handles LVPlaylist.SelectedIndexChanged
        SetPlaylistStatus()
        AlbumArtIndex = 0
    End Sub
    Private Sub LVPlaylist_BeforeEdit(item As ListViewItem, subItemIndex As Integer, ByRef cancel As Boolean) Handles LVPlaylist.BeforeEdit
        item.SubItems(subItemIndex).Tag = item.SubItems(subItemIndex).Text
    End Sub
    Private Sub LVPlaylist_SubItemEdited(item As ListViewItem, subItemIndex As Integer, newValue As String) Handles LVPlaylist.SubItemEdited

        ' Only enforce uniqueness on the Name column
        If subItemIndex <> 0 Then Exit Sub

        Dim trimmed = newValue.Trim()

        ' Empty names are not allowed
        If trimmed = String.Empty Then
            item.SubItems(subItemIndex).Text = item.SubItems(subItemIndex).Tag.ToString()
            Exit Sub
        End If

        ' If valid, update the Tag to the new value
        item.SubItems(subItemIndex).Tag = trimmed

    End Sub
    Private Sub LVPlaylist_AfterEdit(item As ListViewItem, subItemIndex As Integer, newValue As String) Handles LVPlaylist.AfterEdit
        LVPlaylist.EditableColumns(0) = False
        RaiseEvent PlaylistChanged()
    End Sub
    Private Sub Panel_DoubleClick(sender As Object, e As EventArgs) Handles PanelMedia.DoubleClick, PanelVisualizer.DoubleClick
        ToggleMaximized()
    End Sub
    Private Sub PanelVisualizer_Resize(sender As Object, e As EventArgs) Handles PanelVisualizer.Resize
        VisualizerHost?.ResizeHost()
    End Sub
    Private Sub MenuPlayer_DoubleClick(sender As Object, e As EventArgs) Handles MenuPlayer.DoubleClick
        'Debug.Print(MenuPlayer.PointToClient(MousePosition).ToString)
        'Debug.Print(MIPlayMode.Bounds.ToString)
        Dim p As Point = MenuPlayer.PointToClient(MousePosition)
        Dim rPlayMode As Rectangle = MIPlayMode.Bounds
        Dim rLyrics As Rectangle = MILyrics.Bounds
        If Not (p.X >= rPlayMode.Left And p.Y >= rPlayMode.Top And p.X <= rPlayMode.Right And p.Y <= rPlayMode.Bottom) AndAlso
           Not (p.X >= rLyrics.Left And p.Y >= rLyrics.Top And p.X <= rLyrics.Right And p.Y <= rLyrics.Bottom) Then
            ToggleMaximized()
        End If
    End Sub
    Private Sub MIFile_MouseEnter(sender As Object, e As EventArgs) Handles MIFile.MouseEnter
        MIFile.ForeColor = Color.Black
    End Sub
    Private Sub MIFile_MouseLeave(sender As Object, e As EventArgs) Handles MIFile.MouseLeave
        If Not MIFile.DropDown.Visible Then MIFile.ForeColor = App.CurrentTheme.AccentTextColor
    End Sub
    Private Sub MIFile_DropDownOpening(sender As Object, e As EventArgs) Handles MIFile.DropDownOpening
        If LVPlaylist.Items.Count = 0 Then
            MISavePlaylist.Enabled = False
        Else
            MISavePlaylist.Enabled = True
        End If
    End Sub
    Private Sub MIFile_DropDownClosed(sender As Object, e As EventArgs) Handles MIFile.DropDownClosed
        If Not MIFile.Selected Then MIFile.ForeColor = App.CurrentTheme.AccentTextColor
    End Sub
    Private Sub MIOpen_Click(sender As Object, e As EventArgs) Handles MIOpen.Click
        AddToPlaylistFromFile()
    End Sub
    Private Sub MIOpenURL_Click(sender As Object, e As EventArgs) Handles MIOpenURL.Click
        OpenURL()
    End Sub
    Private Sub MIOpenPlaylist_Click(sender As Object, e As EventArgs) Handles MIOpenPlaylist.Click
        OpenPlaylist()
    End Sub
    Private Sub MISavePlaylist_Click(sender As Object, e As EventArgs) Handles MISavePlaylist.Click
        SavePlaylistAs()
    End Sub
    Private Sub MIExit_Click(sender As Object, e As EventArgs) Handles MIExit.Click
        App.ExitApp()
    End Sub
    Private Sub MIView_MouseEnter(sender As Object, e As EventArgs) Handles MIView.MouseEnter
        MIView.ForeColor = Color.Black
    End Sub
    Private Sub MIView_MouseLeave(sender As Object, e As EventArgs) Handles MIView.MouseLeave
        If Not MIView.DropDown.Visible Then MIView.ForeColor = App.CurrentTheme.AccentTextColor
    End Sub
    Private Sub MIViewDropDownOpening(sender As Object, e As EventArgs) Handles MIView.DropDownOpening
        If Not PlayState = PlayStates.Stopped AndAlso App.VideoExtensionDictionary.ContainsKey(Path.GetExtension(_player.Path)) Then
            MIFullscreen.Enabled = True
        Else
            MIFullscreen.Enabled = False
        End If
        MIViewQueue.Text = MIViewQueue.Text.TrimEnd(App.TrimEndSearch) + " (" + Queue.Count.ToString + ")"
        If Queue.Count = 0 Then
            MIViewQueue.Enabled = False
        Else
            MIViewQueue.Enabled = True
        End If
        If App.CompanionServerRunning Or LiveAudioServer.IsListening Then
            MIViewClients.Visible = True

            Dim clients = App.CompanionControlServer.ClientCount
            Dim listeners = LiveAudioServer.ConnectedClientCount
            MIViewClients.Text = $"Clients ({clients}) && Listeners ({listeners})"
            If clients = 0 And listeners = 0 Then
                MIViewClients.Enabled = False
            Else
                MIViewClients.Enabled = True
            End If

        Else
            MIViewClients.Visible = False
        End If
    End Sub
    Private Sub MIView_DropDownClosed(sender As Object, e As EventArgs) Handles MIView.DropDownClosed
        If Not MIView.Selected Then MIView.ForeColor = App.CurrentTheme.AccentTextColor
    End Sub
    Private Sub MIFullscreenClick(sender As Object, e As EventArgs) Handles MIFullscreen.Click
        FullScreen = True
    End Sub
    Private Sub MIMiniPlayer_Click(sender As Object, e As EventArgs) Handles MIMiniPlayer.Click
        App.SetMiniPlayer()
    End Sub
    Private Sub MIViewQueue_Click(sender As Object, e As EventArgs) Handles MIViewQueue.Click
        Dim frm As New PlayerQueue
        frm.ShowDialog()
    End Sub
    Private Sub MIDirectory_Click(sender As Object, e As EventArgs) Handles MIDirectory.Click
        App.ShowDirectory()
    End Sub
    Private Sub MIViewHistory_Click(sender As Object, e As EventArgs) Handles MIViewHistory.Click
        App.ShowHistory()
    End Sub
    Private Sub MIViewClients_Click(sender As Object, e As EventArgs) Handles MIViewClients.Click
        App.ShowCompanionClients()
    End Sub
    Private Sub MIOptionsClick(sender As Object, e As EventArgs) Handles MIOptions.Click
        ShowOptions()
    End Sub
    Private Sub MIVisualizer_Click(sender As Object, e As EventArgs) Handles MIVisualizer.Click
        If Visualizer Then
            VisualizerOff()
            ShowMedia()
        Else
            VisualizerOn()
            ShowMedia()
        End If
    End Sub
    Private Sub MILyrics_Click(sender As Object, e As EventArgs) Handles MILyrics.Click
        If Lyrics Then
            LyricsOff()
            ShowMedia()
        Else
            LyricsOn()
            ShowMedia()
        End If
    End Sub
    Private Sub MIPlayMode_Click(sender As Object, e As EventArgs) Handles MIPlayMode.Click
        Dim newIndex As Byte = CType(App.Settings.PlayMode + 1, Byte)
        If newIndex = [Enum].GetNames(GetType(App.PlayModes)).Length Then
            newIndex = 0
        End If
        App.Settings.PlayMode = CType(newIndex, App.PlayModes)
        ShowPlayMode()
        SetTipPlayer()
    End Sub
    Private Sub MIPlayMode_MouseEnter(sender As Object, e As EventArgs) Handles MIPlayMode.MouseEnter
        MIPlayMode.ForeColor = Color.Black
    End Sub
    Private Sub MIPlayMode_MouseLeave(sender As Object, e As EventArgs) Handles MIPlayMode.MouseLeave
        MIPlayMode.ForeColor = App.CurrentTheme.AccentTextColor
    End Sub
    Private Sub MILibraryClick(sender As Object, e As EventArgs) Handles MILibrary.Click
        App.ShowLibrary()
    End Sub
    Private Sub MILibrary_MouseEnter(sender As Object, e As EventArgs) Handles MILibrary.MouseEnter
        MILibrary.ForeColor = Color.Black
    End Sub
    Private Sub MILibrary_MouseLeave(sender As Object, e As EventArgs) Handles MILibrary.MouseLeave
        MILibrary.ForeColor = App.CurrentTheme.AccentTextColor
    End Sub
    Private Sub MIShowHelpClick(sender As Object, e As EventArgs) Handles MIShowHelp.Click
        ShowHelp()
    End Sub
    Private Sub MIShowLogClick(sender As Object, e As EventArgs) Handles MIShowLog.Click
        If App.FrmLog Is Nothing Then
            ShowLog()
        Else
            ShowLog(True)
        End If
    End Sub
    Private Sub MIShowAboutClick(sender As Object, e As EventArgs) Handles MIShowAbout.Click
        ShowAbout()
    End Sub
    Private Sub MIAbout_MouseEnter(sender As Object, e As EventArgs) Handles MIAbout.MouseEnter
        MIAbout.ForeColor = Color.Black
    End Sub
    Private Sub MIAbout_MouseLeave(sender As Object, e As EventArgs) Handles MIAbout.MouseLeave
        If Not MIAbout.DropDown.Visible Then MIAbout.ForeColor = App.CurrentTheme.AccentTextColor
    End Sub
    Private Sub MIAbout_DropDownClosed(sender As Object, e As EventArgs) Handles MIAbout.DropDownClosed
        If Not MIAbout.Selected Then MIAbout.ForeColor = App.CurrentTheme.AccentTextColor
    End Sub
    Private Sub CMPlaylist_Opening(sender As Object, e As System.ComponentModel.CancelEventArgs) Handles CMPlaylist.Opening
        If LVPlaylist.SelectedItems.Count > 0 Then
            SetPlaylistToolTip()
            Dim tiptext As String = App.History.Find(Function(p) p.Path = LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)?.ToString
            If TipPlaylist IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(tiptext) Then TipPlaylist.ShowTooltipAt(New Point(CMPlaylist.Location.X, CMPlaylist.Location.Y - 36), tiptext)
        End If
        If LVPlaylist.Items.Count = 0 Then
            CMIClearPlaylist.Enabled = False
            CMIShowCurrent.Enabled = False
        Else
            CMIClearPlaylist.Enabled = True
            CMIShowCurrent.Enabled = True
        End If
        If LVPlaylist.SelectedItems.Count = 0 Then
            CMIPlaylistRemove.Enabled = False
            CMIEditTitle.Enabled = False
            CMIRating.Enabled = False
            CMIExclude.Visible = False
            CMIViewInLibrary.Visible = False
            CMIEditTag.Visible = False
            CMIEditTag.Text = "Edit Tag"
            CMIPlaylistRemove.Text = CMIPlaylistRemove.Text.TrimEnd(App.TrimEndSearch)
            CMICopyTitle.ToolTipText = String.Empty
            CMICopyFileName.ToolTipText = String.Empty
            CMICopyFilePath.ToolTipText = String.Empty
            CMICopyTitle.Enabled = False
            CMICopyFileName.Enabled = False
            CMICopyFilePath.Enabled = False
            CMIHelperApp1.Visible = False
            CMIHelperApp2.Visible = False
            CMIOpenLocation.Visible = False
            TSSeparatorExternalTools.Visible = False
        Else
            CMIPlaylistRemove.Enabled = True
            CMIEditTitle.Enabled = True
            CMIRating.Enabled = True
            CMIExclude.Visible = True
            CMIViewInLibrary.Visible = True
            CMIEditTag.Visible = True
            If LVPlaylist.SelectedItems.Count = 1 Then
                CMIEditTag.Text = "Edit Tag"
            Else
                CMIEditTag.Text = "Edit Tags " & "(" & LVPlaylist.SelectedItems.Count.ToString & ")"
            End If
            CMIPlaylistRemove.Text = CMIPlaylistRemove.Text.TrimEnd(App.TrimEndSearch)
            CMIPlaylistRemove.Text += " (" + LVPlaylist.SelectedItems.Count.ToString + ")"
            CMICopyTitle.ToolTipText = LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Title").Index).Text
            CMICopyFileName.ToolTipText = IO.Path.GetFileNameWithoutExtension(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            CMICopyFilePath.ToolTipText = LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text
            CMICopyTitle.Enabled = True
            CMICopyFileName.Enabled = True
            CMICopyFilePath.Enabled = True
            CMIOpenLocation.Visible = True
            TSSeparatorExternalTools.Visible = True
        End If
        If LVPlaylist.SelectedItems.Count > 0 Then
            CMIPlay.Enabled = True
            CMIQueue.Enabled = True
            CMIPlayWithWindows.Enabled = True
            Select Case App.Settings.PlaylistDefaultAction
                Case App.PlaylistActions.Play
                    CMIPlay.Font = New Font(CMIPlay.Font, FontStyle.Bold)
                    CMIQueue.Font = New Font(CMIQueue.Font, FontStyle.Regular)
                Case App.PlaylistActions.Queue
                    CMIPlay.Font = New Font(CMIPlay.Font, FontStyle.Regular)
                    CMIQueue.Font = New Font(CMIQueue.Font, FontStyle.Bold)
            End Select
            Dim selectedItem As ListViewItem = LVPlaylist.SelectedItems(0)
            Dim selectedPath As String = selectedItem.SubItems(LVPlaylist.Columns("Path").Index).Text
            Dim historySong As Song = App.History.FirstOrDefault(Function(h) String.Equals(h.Path, selectedPath, StringComparison.OrdinalIgnoreCase))
            If historySong Is Nothing Then
                CMIViewInLibrary.Visible = False
                CMIEditTag.Visible = False
                CMIHelperApp1.Visible = False
                CMIHelperApp2.Visible = False
                CMIOpenLocation.Visible = False
                TSSeparatorExternalTools.Visible = False
            Else
                Dim src As MediaSourceTypes = historySong.SourceType
                If src = App.MediaSourceTypes.File Then
                    CMIViewInLibrary.Visible = True
                    CMIEditTag.Visible = True
                    If IO.File.Exists(App.Settings.HelperApp1Path) Then
                        CMIHelperApp1.Text = "Open with " + App.Settings.HelperApp1Name
                        CMIHelperApp1.Image = Skye.WinAPI.GetApplicationIcon(App.Settings.HelperApp1Path).ToBitmap
                        CMIHelperApp1.Visible = True
                    Else
                        CMIHelperApp1.Visible = False
                    End If
                    If IO.File.Exists(App.Settings.HelperApp2Path) Then
                        CMIHelperApp2.Text = "Open with " + App.Settings.HelperApp2Name
                        CMIHelperApp2.Image = Skye.WinAPI.GetApplicationIcon(App.Settings.HelperApp2Path).ToBitmap
                        CMIHelperApp2.Visible = True
                    Else
                        CMIHelperApp2.Visible = False
                    End If
                    CMIOpenLocation.Visible = True
                    TSSeparatorExternalTools.Visible = True
                Else
                    CMIViewInLibrary.Visible = False
                    CMIEditTag.Visible = False
                    CMIHelperApp1.Visible = False
                    CMIHelperApp2.Visible = False
                    CMIOpenLocation.Visible = False
                    TSSeparatorExternalTools.Visible = False
                End If
            End If

            ' Excluded
            Dim allExcluded As Boolean = True
            For Each lvi As ListViewItem In LVPlaylist.SelectedItems
                Dim isEx As Boolean = False
                If lvi.SubItems("Excluded") IsNot Nothing Then
                    Boolean.TryParse(lvi.SubItems("Excluded").Text, isEx)
                End If
                If Not isEx Then
                    allExcluded = False
                    Exit For
                End If
            Next
            If allExcluded Then
                CMIExclude.Text = If(LVPlaylist.SelectedItems.Count > 1, "Include Selected Tracks", "Include Track")
            Else
                CMIExclude.Text = If(LVPlaylist.SelectedItems.Count > 1, "Exclude Selected Tracks", "Exclude Track")
            End If

        Else
            CMIPlay.Font = New Font(CMIPlay.Font, FontStyle.Regular)
            CMIQueue.Font = New Font(CMIQueue.Font, FontStyle.Regular)
            CMIPlay.Enabled = False
            CMIQueue.Enabled = False
            CMIPlayWithWindows.Enabled = False
        End If
    End Sub
    Private Sub CMPlaylist_Closing(sender As Object, e As ToolStripDropDownClosingEventArgs) Handles CMPlaylist.Closing
        TipPlaylist?.HideTooltip()
        TipPlaylist?.Dispose()
        TipPlaylist = Nothing
    End Sub
    Private Sub CMIPlay_Click(sender As Object, e As EventArgs) Handles CMIPlay.Click
        PlayFromPlaylist()
    End Sub
    Private Sub CMIQueue_Click(sender As Object, e As EventArgs) Handles CMIQueue.Click
        CMPlaylist.Close()
        QueueFromPlaylist()
    End Sub
    Private Sub CMIPlayWithWindowsClick(sender As Object, e As EventArgs) Handles CMIPlayWithWindows.Click
        If LVPlaylist.SelectedItems.Count > 0 Then App.PlayWithWindows(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
    End Sub
    Private Sub CMIPlaylistAddClick(sender As Object, e As EventArgs) Handles CMIPlaylistAdd.Click
        AddToPlaylistFromFile()
    End Sub
    Private Sub CMIPlaylistRemoveClick(sender As Object, e As EventArgs) Handles CMIPlaylistRemove.Click
        PlaylistRemoveItems()
    End Sub
    Private Sub CMIClearPlaylistClick(sender As Object, e As EventArgs) Handles CMIClearPlaylist.Click
        LVPlaylist.Items.Clear()
        RaiseEvent PlaylistChanged()
    End Sub
    Private Sub CMIEditTitle_Click(sender As Object, e As EventArgs) Handles CMIEditTitle.Click
        Dim lvi = LVPlaylist.SelectedItems(0)
        LVPlaylist.EditableColumns(0) = True
        LVPlaylist.EditSubItem(lvi, 0)
    End Sub
    Private Sub CMIShowCurrentClick(sender As Object, e As EventArgs) Handles CMIShowCurrent.Click
        Dim item As ListViewItem = Nothing
        Try
            If _player.Path IsNot Nothing Then item = LVPlaylist.FindItemWithText(_player.Path, True, 0)
            If item IsNot Nothing Then
                LVPlaylist.SelectedItems.Clear()
                item.Selected = True
                'item.EnsureVisible()
                App.EnsureVisibleCentered(LVPlaylist, item.Index)
            End If
        Catch
        End Try
    End Sub
    Private Sub CMIRating5Stars_Click(sender As Object, e As EventArgs) Handles CMIRating5Stars.Click
        If LVPlaylist.SelectedItems.Count > 0 Then
            Dim hindex As Integer = App.History.FindIndex(Function(p) p.Path = LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            Dim hsong As App.Song = App.History(hindex)
            hsong.Rating = 5
            App.History(hindex) = hsong
            UpdateHistoryInPlaylist(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            hsong = Nothing
        End If
    End Sub
    Private Sub CMIRating4Stars_Click(sender As Object, e As EventArgs) Handles CMIRating4Stars.Click
        If LVPlaylist.SelectedItems.Count > 0 Then
            Dim hindex As Integer = App.History.FindIndex(Function(p) p.Path = LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            Dim hsong As App.Song = App.History(hindex)
            hsong.Rating = 4
            App.History(hindex) = hsong
            UpdateHistoryInPlaylist(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            hsong = Nothing
        End If
    End Sub
    Private Sub CMIRating3Stars_Click(sender As Object, e As EventArgs) Handles CMIRating3Stars.Click
        If LVPlaylist.SelectedItems.Count > 0 Then
            Dim hindex As Integer = App.History.FindIndex(Function(p) p.Path = LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            Dim hsong As App.Song = App.History(hindex)
            hsong.Rating = 3
            App.History(hindex) = hsong
            UpdateHistoryInPlaylist(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            hsong = Nothing
        End If
    End Sub
    Private Sub CMIRating2Stars_Click(sender As Object, e As EventArgs) Handles CMIRating2Stars.Click
        If LVPlaylist.SelectedItems.Count > 0 Then
            Dim hindex As Integer = App.History.FindIndex(Function(p) p.Path = LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            Dim hsong As App.Song = App.History(hindex)
            hsong.Rating = 2
            App.History(hindex) = hsong
            UpdateHistoryInPlaylist(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            hsong = Nothing
        End If
    End Sub
    Private Sub CMIRating1Star_Click(sender As Object, e As EventArgs) Handles CMIRating1Star.Click
        If LVPlaylist.SelectedItems.Count > 0 Then
            Dim hindex As Integer = App.History.FindIndex(Function(p) p.Path = LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            Dim hsong As App.Song = App.History(hindex)
            hsong.Rating = 1
            App.History(hindex) = hsong
            UpdateHistoryInPlaylist(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            hsong = Nothing
        End If
    End Sub
    Private Sub CMIExclude_Click(sender As Object, e As EventArgs) Handles CMIExclude.Click
        If LVPlaylist.SelectedItems.Count = 0 Then Exit Sub

        ' 1. Determine if ALL currently selected items are excluded
        Dim allExcluded As Boolean = True
        For Each lvi As ListViewItem In LVPlaylist.SelectedItems
            Dim isEx As Boolean = False
            If lvi.SubItems("Excluded") IsNot Nothing Then
                Boolean.TryParse(lvi.SubItems("Excluded").Text, isEx)
            End If
            If Not isEx Then
                allExcluded = False
                Exit For
            End If
        Next

        ' 2. Target state: If all are excluded, set them all to False (Include). Otherwise, set all to True (Exclude).
        Dim targetStatus As Boolean = Not allExcluded
        LVPlaylist.BeginUpdate()
        For Each lvi As ListViewItem In LVPlaylist.SelectedItems
            If lvi.SubItems("Excluded") IsNot Nothing Then
                lvi.SubItems("Excluded").Text = targetStatus.ToString()
            End If
        Next
        LVPlaylist.EndUpdate()

        RaiseEvent PlaylistChanged()
    End Sub
    Private Sub CMIViewInLibraryClick(sender As Object, e As EventArgs) Handles CMIViewInLibrary.Click
        If LVPlaylist.SelectedItems.Count > 0 Then App.FrmLibrary.Show(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
    End Sub
    Private Sub CMIEditTag_Click(sender As Object, e As EventArgs) Handles CMIEditTag.Click
        EditTags()
    End Sub
    Private Sub CMIHelperApp1Click(sender As Object, e As EventArgs) Handles CMIHelperApp1.Click
        If LVPlaylist.SelectedItems.Count > 0 Then
            Dim selectedFiles As New List(Of String)
            For Each item As ListViewItem In LVPlaylist.SelectedItems
                selectedFiles.Add(item.SubItems(LVPlaylist.Columns("Path").Index).Text)
            Next
            App.HelperApp1(selectedFiles)
        End If
    End Sub
    Private Sub CMIHelperApp2Click(sender As Object, e As EventArgs) Handles CMIHelperApp2.Click
        If LVPlaylist.SelectedItems.Count > 0 Then
            Dim selectedFiles As New List(Of String)
            For Each item As ListViewItem In LVPlaylist.SelectedItems
                selectedFiles.Add(item.SubItems(LVPlaylist.Columns("Path").Index).Text)
            Next
            App.HelperApp2(selectedFiles)
        End If
    End Sub
    Private Sub CMIOpenLocationClick(sender As Object, e As EventArgs) Handles CMIOpenLocation.Click
        If LVPlaylist.SelectedItems.Count > 0 Then App.OpenFileLocation(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
    End Sub
    Private Sub CMICopyTitleClick(sender As Object, e As EventArgs) Handles CMICopyTitle.Click
        If LVPlaylist.SelectedItems.Count > 0 Then Clipboard.SetText(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Title").Index).Text)
    End Sub
    Private Sub CMICopyFileNameClick(sender As Object, e As EventArgs) Handles CMICopyFileName.Click
        If LVPlaylist.SelectedItems.Count > 0 Then Clipboard.SetText(IO.Path.GetFileNameWithoutExtension(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text))
    End Sub
    Private Sub CMICopyFilePathClick(sender As Object, e As EventArgs) Handles CMICopyFilePath.Click
        If LVPlaylist.SelectedItems.Count > 0 Then Clipboard.SetText(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
    End Sub
    Private Sub PicBoxAlbumArt_MouseDown(sender As Object, e As MouseEventArgs) Handles PicBoxAlbumArt.MouseDown
        Select Case e.Button
            Case MouseButtons.Left
                'Start a timer for single-click
                If PicBoxAlbumArtClickTimer Is Nothing Then
                    PicBoxAlbumArtClickTimer = New Timer With {
                        .Interval = SystemInformation.DoubleClickTime}
                    AddHandler PicBoxAlbumArtClickTimer.Tick,
                        Sub()
                            PicBoxAlbumArtClickTimer?.Stop()
                            PicBoxAlbumArtClickTimer?.Dispose()
                            PicBoxAlbumArtClickTimer = Nothing

                            'Single-click action
                            AlbumArtIndex += CByte(1)
                            ShowMedia()
                        End Sub
                    PicBoxAlbumArtClickTimer.Start()
                    Player_MouseDown(sender, e)
                End If
            Case MouseButtons.Right
        End Select
    End Sub
    Private Sub PicBoxAlbumArt_DoubleClick(sender As Object, e As EventArgs) Handles PicBoxAlbumArt.DoubleClick
        'Cancel pending single-click
        PicBoxAlbumArtClickTimer?.Stop()
        PicBoxAlbumArtClickTimer?.Dispose()
        PicBoxAlbumArtClickTimer = Nothing

        'Double-click action
        ToggleMaximized()
    End Sub
    Private Sub PicBoxVisualizer_DoubleClick(sender As Object, e As EventArgs)
        ToggleMaximized()
    End Sub
    Private Sub LblPosition_MouseUp(sender As Object, e As MouseEventArgs) Handles LblPosition.MouseUp
        App.Settings.PlayerPositionShowElapsed = Not App.Settings.PlayerPositionShowElapsed
        ShowPosition()
        SetTipPlayer()
    End Sub
    Private Sub LblPosition_DoubleClick(sender As Object, e As EventArgs) Handles LblPosition.DoubleClick
        ToggleMaximized()
    End Sub
    Private Sub LblDuration_DoubleClick(sender As Object, e As EventArgs) Handles LblDuration.DoubleClick
        ToggleMaximized()
    End Sub
    Private Sub LblPlaylistCount_DoubleClick(sender As Object, e As EventArgs) Handles LblPlaylistCount.DoubleClick
        ToggleMaximized()
    End Sub
    Private Sub LblMedia_Paint(sender As Object, e As PaintEventArgs) Handles LblMedia.Paint

        'Paint the parent background first
        If LblMedia.Parent IsNot Nothing Then
            Dim state = e.Graphics.Save()
            e.Graphics.TranslateTransform(-LblMedia.Left, -LblMedia.Top)
            Dim pe As New PaintEventArgs(e.Graphics, LblMedia.Parent.ClientRectangle)
            InvokePaintBackground(LblMedia.Parent, pe)
            InvokePaint(LblMedia.Parent, pe)
            e.Graphics.Restore(state)
        End If

        Dim flags As TextFormatFlags = TextFormatFlags.EndEllipsis Or TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine
        TextRenderer.DrawText(e.Graphics, LblMedia.Text, LblMedia.Font, LblMedia.ClientRectangle, LblMedia.ForeColor, flags)

    End Sub
    Private Sub LblMedia_DoubleClick(sender As Object, e As EventArgs) Handles LblMedia.DoubleClick
        ToggleMaximized()
    End Sub
    Private Sub TxtBoxPlaylistSearch_KeyPress(sender As Object, e As KeyPressEventArgs) Handles TxtBoxPlaylistSearch.KeyPress
        Select Case e.KeyChar
            Case Convert.ToChar(Keys.Escape)
                ResetTxtBoxPlaylistSearch()
                LVPlaylist.Focus()
                e.Handled = True
        End Select
    End Sub
    Private Sub TxtBoxPlaylistSearch_Enter(sender As Object, e As EventArgs) Handles TxtBoxPlaylistSearch.Enter
        If TxtBoxPlaylistSearch.Text = PlaylistSearchTitle Then
            TxtBoxPlaylistSearch.ResetText()
            TxtBoxPlaylistSearch.ForeColor = App.CurrentTheme.AccentTextColor
        End If
    End Sub
    Private Sub TxtBoxPlaylistSearch_Leave(sender As Object, e As EventArgs) Handles TxtBoxPlaylistSearch.Leave
        If TxtBoxPlaylistSearch.Text = String.Empty Or Not ListBoxPlaylistSearch.Focused Then
            ResetTxtBoxPlaylistSearch()
        End If
    End Sub
    Private Sub TxtBoxPlaylistSearchTextChanged(sender As Object, e As EventArgs) Handles TxtBoxPlaylistSearch.TextChanged
        If TxtBoxPlaylistSearch.Text Is String.Empty And ListBoxPlaylistSearch.Visible Then
            ListBoxPlaylistSearch.Visible = False
            PlaylistSearchItems.Clear()
        ElseIf TxtBoxPlaylistSearch.Text IsNot String.Empty And TxtBoxPlaylistSearch.Text IsNot PlaylistSearchTitle Then
            PlaylistSearchItems.Clear()
            For Each item As ListViewItem In LVPlaylist.Items
                If item.Text.ToLower.Contains(TxtBoxPlaylistSearch.Text.ToLower) Then PlaylistSearchItems.Add(item)
            Next
            ListBoxPlaylistSearch.Items.Clear()
            If PlaylistSearchItems.Count > 0 Then
                For Each item As ListViewItem In PlaylistSearchItems
                    ListBoxPlaylistSearch.Items.Add(item.Text)
                Next
                ListBoxPlaylistSearch.Visible = True
            End If
        End If
    End Sub
    Private Sub ListBoxPlaylistSearchSelectedIndexChanged(sender As Object, e As EventArgs) Handles ListBoxPlaylistSearch.SelectedIndexChanged
        If ListBoxPlaylistSearch.SelectedItems.Count = 1 Then
            'LVPlaylist.EnsureVisible(PlaylistSearchItems.Item(ListBoxPlaylistSearch.SelectedIndex).Index)
            App.EnsureVisibleCentered(LVPlaylist, PlaylistSearchItems.Item(ListBoxPlaylistSearch.SelectedIndex).Index)
            LVPlaylist.SelectedIndices.Clear()
            LVPlaylist.SelectedIndices.Add(PlaylistSearchItems.Item(ListBoxPlaylistSearch.SelectedIndex).Index)
            ResetTxtBoxPlaylistSearch()
            LVPlaylist.Select()
            Select Case App.Settings.PlaylistSearchAction
                Case App.PlaylistActions.Play
                    PlayFromPlaylist()
                Case App.PlaylistActions.Queue
                    QueueFromPlaylist()
            End Select
        End If
    End Sub
    Private Sub CoBoxPlaylists_DropDown(sender As Object, e As EventArgs) Handles CoBoxPlaylists.DropDown
        TipPlayerEX.HideTooltip()
    End Sub
    Private Sub CoBoxPlaylists_SelectedIndexChanged(sender As Object, e As EventArgs) Handles CoBoxPlaylists.SelectedIndexChanged
        If CoBoxPlaylists.SelectedItem Is Nothing Then Return
        Dim selectedPlaylist As String = CoBoxPlaylists.SelectedItem.ToString()
        CurrentPlaylist = selectedPlaylist
    End Sub
    Private Sub BtnPlayMouseDown(sender As Object, e As MouseEventArgs) Handles BtnPlay.MouseDown
        TogglePlay()
    End Sub
    Private Sub BtnStopMouseDown(sender As Object, e As MouseEventArgs) Handles BtnStop.MouseDown
        UserStopPlay()
        LVPlaylist.Focus()
    End Sub
    Private Sub BtnReverseMouseDown(sender As Object, e As MouseEventArgs) Handles BtnReverse.MouseDown
        If Not CurrentMediaType = App.MediaSourceTypes.Stream Then
            UpdatePosition(False, 10)
            LVPlaylist.Focus()
        End If
    End Sub
    Private Sub BtnForwardMouseDown(sender As Object, e As MouseEventArgs) Handles BtnForward.MouseDown
        If Not CurrentMediaType = App.MediaSourceTypes.Stream Then
            UpdatePosition(True, 10)
            LVPlaylist.Focus()
        End If
    End Sub
    Private Sub BtnPreviousMouseDown(sender As Object, e As MouseEventArgs) Handles BtnPrevious.MouseDown
        PlayPrevious()
        LVPlaylist.Focus()
    End Sub
    Private Sub BtnNextMouseDown(sender As Object, e As MouseEventArgs) Handles BtnNext.MouseDown
        PlayNext()
        LVPlaylist.Focus()
    End Sub
    Private Sub BtnVolume_MouseDown(sender As Object, e As MouseEventArgs) Handles BtnVolume.MouseDown
        If e.Button = MouseButtons.Right Then
            SetVolumeToolTip()
            TipVolume.ShowTooltipAtCursor("System Volume" & vbCr & "Use MouseWheel to change volume.", My.Resources.ImagePlayerSound16)
        End If
    End Sub
    Private Sub TrackBarPosition_MouseDown(sender As Object, e As MouseEventArgs) Handles TrackBarPosition.MouseDown
        If PlayState = PlayStates.Playing Then TogglePlay()
    End Sub
    Private Sub TrackBarPosition_MouseUp(sender As Object, e As MouseEventArgs) Handles TrackBarPosition.MouseUp
        Dim newposition As Double
        newposition = ((e.X - 7) / (TrackBarPosition.Width - 18)) * (TrackBarPosition.Maximum - TrackBarPosition.Minimum)
        If newposition < 0 Then
            newposition = 0
        ElseIf newposition > TrackBarPosition.Maximum Then
            newposition = TrackBarPosition.Maximum
        End If
        TrackBarPosition.Value = Convert.ToInt32(newposition)
        _player.Position = TrackBarPosition.Value / TrackBarScale
        TogglePlay()
        LVPlaylist.Focus()
    End Sub
    Private Sub TrackBarPosition_MouseWheel(sender As Object, e As MouseEventArgs)
        CType(e, HandledMouseEventArgs).Handled = True
    End Sub

    ' HANDLERS
    Private Async Sub OnPlaybackStarted()
        OnPlay()

        ' ✅ Safe to dispose frmFullScreen:
        ' - When user exits fullscreen manually (ESC key)
        ' - Before next playback starts (OnPlay)
        ' ❌ NOT safe during playback end — LibVLC may be tearing down
        If frmFullScreen IsNot Nothing Then
            frmFullScreen.Close()
            frmFullScreen.Dispose()
            frmFullScreen = Nothing
        End If

        ' ⚠️ VLCViewerHook attach may fail if LibVLC hasn't created its child window yet.
        ' Use retry loop with delay to wait for GetVLCChild() to return valid handle.
        ' Avoid attaching hooks too early after playback starts.

        ' Clean up any previous hook
        If VLCHook IsNot Nothing Then
            VLCHook.ReleaseHandle()
            RemoveHandler VLCHook.SingleClick, AddressOf VLCViewer_SingleClick
            RemoveHandler VLCHook.DoubleClick, AddressOf VLCViewer_DoubleClick
            RemoveHandler VLCHook.RightClick, AddressOf VLCViewer_RightClick
            VLCHook = Nothing
            'Debug.Print("VLC Viewer Hook Detached")
        End If

        ' Attach to the new child
        If App.VideoExtensionDictionary.ContainsKey(Path.GetExtension(_player.Path)) Then
            'Debug.Print("Attaching VLC Viewer Hook...")

            Dim child As IntPtr = IntPtr.Zero
            Dim attempts As Integer = 0

            ' Retry loop to wait for LibVLC to create its child window
            Do
                child = GetVLCChild(VLCViewer.Handle)
                If child <> IntPtr.Zero Then Exit Do
                Await Task.Delay(50)
                attempts += 1
            Loop While attempts < 10

            If child = IntPtr.Zero Then
                Debug.Print("VLC Viewer Hook Failed: No child window found after 10 attempts.")
            Else
                VLCHook = New VLCViewerHook()
                VLCHook.AssignHandle(child)
                AddHandler VLCHook.SingleClick, AddressOf VLCViewer_SingleClick
                AddHandler VLCHook.DoubleClick, AddressOf VLCViewer_DoubleClick
                AddHandler VLCHook.RightClick, AddressOf VLCViewer_RightClick
                'Debug.Print("VLC Viewer Hook Attached")
            End If
        End If

        ' Done here to make sure duration is available
        If CurrentMediaType = MediaSourceTypes.Stream AndAlso _player.Duration > 0 Then TrackBarPosition.Enabled = True
        LblDuration.Text = FormatDuration(_player.Duration)

    End Sub
    Private Sub OnPlaybackEnded()
        PlayState = PlayStates.Stopped
        BtnPlay.Image = App.CurrentTheme.PlayerPlay
        TrackBarPosition.Value = 0
        DBEXLeft.Value = 0
        DBEXRight.Value = 0
        ResetLblPositionText()
        If Not App.Settings.PlayMode = App.PlayModes.None Then
            AutoNext = True
            PlayNext()
        End If
        ' ⚠️ WARNING: Do NOT call FullScreen = False here.
        ' LibVLC is already tearing down its rendering surface.
        ' Reparenting VLCViewer during this moment causes WinForms to freeze.
        ' Let fullscreen collapse naturally — cleanup happens safely elsewhere, in OnPlaybackStarted.
    End Sub
    Private Sub OnMeterDataProcessed(ByVal sender As Object, ByVal e As AudioDataEventArgs)
        If TimerMeter.Enabled Then
            MeterLastUpdate = DateTime.Now
            If e.LeftPeak > MeterPeakLeft Then MeterPeakLeft = e.LeftPeak
            If e.RightPeak > MeterPeakRight Then MeterPeakRight = e.RightPeak
        End If
    End Sub
    Private Sub OnStreamingStatusEventReceived(state As StreamingState, message As String)
        ' Ensure thread safety if background network threads fire this
        If Me.InvokeRequired Then
            Me.Invoke(Sub() OnStreamingStatusEventReceived(state, message))
            Return
        End If

        _currentStreamState = state
        _currentStreamMessage = message

        SetPlaylistStatus()
    End Sub
    Private Sub OnNowPlayingChanged(nptext As String)
        Dim title As String = nptext.Split("@"c)(0).Trim()
        Dim fullTitle As String = title & " @ " & _player.Path.TrimEnd("/"c)

        ' Update title bar
        Text = My.Application.Info.Title & " - " & fullTitle

        ' Update Tray Icon
        App.NIApp.Text = Skye.Common.Trunc(Application.Info.Title & " - " & title, 127)

        ' Fire your existing MiniPlayer event
        PlaylistCurrentText = title
        RaiseEvent TitleChanged(title)

        If CurrentMediaType = App.MediaSourceTypes.Stream AndAlso Not String.IsNullOrWhiteSpace(title) Then ShowNowPlayingToast(PlaylistCurrentText)

    End Sub
    Private Sub OnPlaylistChanged() Handles Me.PlaylistChanged
        MarkPlaylistDirty()
        If App.Settings.EnableCompanionServer Then
            BuildPlaylistJson()
            App.CompanionControlServer.Broadcast("PLAYLIST_CHANGED")
        End If
        RefreshSpeechGrammar()
    End Sub
    Private Sub TimerMeter_Tick(sender As Object, e As EventArgs) Handles TimerMeter.Tick

        ' 1. Only evaluate stale capture if actively playing media
        Dim isPlaying As Boolean = (_player IsNot Nothing AndAlso _player.HasMedia AndAlso PlayState = PlayStates.Playing)

        ' 2. Increase threshold to 1500ms to allow for smooth track transitions and thread scheduling
        If isPlaying AndAlso MeterLastUpdate <> DateTime.MinValue AndAlso (DateTime.Now - MeterLastUpdate).TotalMilliseconds > 2000 Then

            ' Only log if we haven't already logged for this specific stale event
            If _lastStaleMeterLog = DateTime.MinValue Then
                Skye.Common.Log.Write("Audio Meter Data Stale, Resetting Peaks")
                _lastStaleMeterLog = DateTime.Now
            End If

            DBEXLeft.Value = 0
            DBEXRight.Value = 0
            DBEXVertLeft.Value = 0
            DBEXVertRight.Value = 0

            RestartMeterCapture()
            Return
        Else
            _lastStaleMeterLog = DateTime.MinValue
        End If

        ' 3. Normal rendering
        If isPlaying Then
            Dim leftScaled As Single = MeterPeakLeft * 100.0F
            Dim rightScaled As Single = MeterPeakRight * 100.0F
            Dim leftVal As Integer = CInt(Math.Max(0, Math.Min(DBEXLeft.Maximum, leftScaled)))
            Dim rightVal As Integer = CInt(Math.Max(0, Math.Min(DBEXRight.Maximum, rightScaled)))

            DBEXLeft.Value = leftVal
            DBEXRight.Value = rightVal
            DBEXVertLeft.Value = leftVal
            DBEXVertRight.Value = rightVal

            ' Smooth decay
            Dim decay As Single = 0.92F
            MeterPeakLeft *= decay
            MeterPeakRight *= decay
        Else
            ' Zero meters when stopped or paused
            DBEXLeft.Value = 0
            DBEXRight.Value = 0
            DBEXVertLeft.Value = 0
            DBEXVertRight.Value = 0
        End If

    End Sub
    Private Sub TimerPosition_Tick(sender As Object, e As EventArgs) Handles TimerPosition.Tick
        If _player IsNot Nothing AndAlso _player.HasMedia AndAlso PlayState = PlayStates.Playing Then ShowPosition()
    End Sub
    Private Sub TimerShowMedia_Tick(sender As Object, e As EventArgs) Handles TimerShowMedia.Tick
        TimerShowMedia.Stop()
        ShowMedia()
        If Not CurrentMediaType = MediaSourceTypes.Stream Then ShowNowPlayingToast(PlaylistCurrentText)
        App.BroadcastNowPlaying()
    End Sub
    Private Sub TimerStatus_Tick(sender As Object, e As EventArgs) Handles TimerStatus.Tick
        TimerStatus.Stop()
        SetPlaylistStatus()
    End Sub
    Private Sub TimerLyrics_Tick(sender As Object, e As EventArgs) Handles TimerLyrics.Tick
        If _player IsNot Nothing AndAlso _player.HasMedia AndAlso PlayState = PlayStates.Playing AndAlso HasLyricsSynced Then

            Dim pos As TimeSpan = TimeSpan.FromSeconds(_player.Position)

            'Find the index of the last lyric whose time is <= current position
            Dim currentIndex As Integer = LyricsSynced.FindLastIndex(Function(l) l.Time <= pos)

            'Get the text safely (empty if we're before the first line)
            Dim currentText As String = If(currentIndex >= 0, LyricsSynced(currentIndex).Text, String.Empty)

            If Lyrics Then

                'Only update if the line actually changed
                If currentIndex <> LastLyricsIndex AndAlso currentIndex >= 0 Then
                    'Reset the old line
                    If LastLyricsIndex >= 0 AndAlso LastLyricsIndex < RTBLyrics.Lines.Length Then
                        Dim startOld = RTBLyrics.GetFirstCharIndexFromLine(LastLyricsIndex)
                        Dim lengthOld = RTBLyrics.Lines(LastLyricsIndex).Length
                        RTBLyrics.Select(startOld, lengthOld)
                        RTBLyrics.SelectionFont = New Font(RTBLyrics.Font, FontStyle.Regular)
                    End If

                    'Bold the new line
                    If currentIndex < RTBLyrics.Lines.Length Then
                        Dim startNew = RTBLyrics.GetFirstCharIndexFromLine(currentIndex)
                        Dim lengthNew = RTBLyrics.Lines(currentIndex).Length
                        RTBLyrics.Select(startNew, lengthNew)
                        RTBLyrics.SelectionFont = New Font(RTBLyrics.Font, FontStyle.Bold)

                        Dim firstVisible = RTBLyrics.GetLineFromCharIndex(RTBLyrics.GetCharIndexFromPosition(New Point(0, 0)))
                        Dim lastVisible = RTBLyrics.GetLineFromCharIndex(RTBLyrics.GetCharIndexFromPosition(New Point(0, RTBLyrics.Height - 1)))
                        If currentIndex < firstVisible OrElse currentIndex > lastVisible Then
                            RTBLyrics.ScrollToCaret()
                        End If

                        RTBLyrics.DeselectAll()
                    End If

                    LastLyricsIndex = currentIndex
                End If
            Else
                'Album art view: always keep label in sync
                If LblMedia.Text <> currentText Then LblMedia.Text = currentText
                If Not LblMedia.Visible Then LblMedia.Visible = True
            End If
        Else
            LblMedia.Text = String.Empty
        End If
    End Sub
    Private Sub TimerStreamMeta_Tick(sender As Object, e As EventArgs) Handles TimerStreamMeta.Tick
        If Not PlayState = PlayStates.Playing Then Exit Sub
        If Not CurrentMediaType = App.MediaSourceTypes.Stream Then Exit Sub
        If Not _player.Duration = 0 Then Exit Sub

        PollStreamMetadata()

    End Sub
    Private Sub TimerPlaylistAutoSave_Tick(sender As Object, e As EventArgs) Handles TimerPlaylistAutoSave.Tick
        TimerPlaylistAutoSave.Stop()

        If _playlistDirty Then
            SavePlaylist()
            _playlistDirty = False
        End If
    End Sub

    ' METHODS
    Friend Sub RaiseEventPlaylistChanged()
        RaiseEvent PlaylistChanged()
    End Sub
    Private Function IsExcluded(item As ListViewItem) As Boolean
        If item Is Nothing Then Return False
        Dim isEx As Boolean = False
        If item.SubItems("Excluded") IsNot Nothing Then
            Boolean.TryParse(item.SubItems("Excluded").Text, isEx)
        End If
        Return isEx
    End Function
    Private Function FormatDuration(duration As Double) As String
        Dim dur As TimeSpan = TimeSpan.FromSeconds(duration)
        Dim durstr As String = ""
        If dur.Hours > 0 Then
            durstr &= dur.Hours.ToString
            durstr &= ":"
        End If
        If dur.Minutes < 10 Then durstr &= "0"
        durstr &= dur.Minutes.ToString
        durstr &= ":"
        If dur.Seconds < 10 Then durstr &= "0"
        durstr &= dur.Seconds.ToString
        Return durstr
    End Function
    Private Function FormatPosition(position As Double) As String
        Dim pos As TimeSpan = TimeSpan.FromSeconds(position)
        Dim posstr As String = ""
        If Not App.Settings.PlayerPositionShowElapsed Then posstr = "-"
        If pos.Hours > 0 Then
            posstr &= pos.Hours.ToString
            posstr &= ":"
        End If
        If pos.Minutes < 10 Then posstr &= "0"
        posstr &= pos.Minutes.ToString
        posstr &= ":"
        If pos.Seconds < 10 Then posstr &= "0"
        posstr &= pos.Seconds.ToString
        Return posstr
    End Function
    Private Function RandomHistoryFull() As Boolean
        RandomHistoryFull = True
        For Each item As ListViewItem In LVPlaylist.Items
            If Not RandomHistory.Contains(item.SubItems(LVPlaylist.Columns("Path").Index).Text) Then
                RandomHistoryFull = False
                Exit For
            End If
        Next
    End Function
    Private Function VideoGetHeight(width As Integer) As Integer
        If _player.HasMedia Then
            Try
                'Debug.Print("Calculating video height: VideoWidth=" + _player.VideoWidth.ToString + ", VideoHeight=" + _player.VideoHeight.ToString)
                Return CInt(Int(_player.VideoHeight * (width / _player.VideoWidth)))
            Catch ex As Exception
                Debug.Print("Error calculating video height: " + ex.Message)
                Return 0
            End Try
        Else
            Return 0
        End If
    End Function
    Private Function VideoGetWidth(height As Integer) As Integer
        If _player.HasMedia Then
            Try
                Return CInt(Int(_player.VideoWidth * (height / _player.VideoHeight)))
            Catch ex As Exception
                Debug.Print("Error calculating video width: " + ex.Message)
                Return 0
            End Try
        Else
            Return 0
        End If
    End Function
    Private Async Sub PollStreamMetadata()
        Dim url As String = _player.Path
        If String.IsNullOrWhiteSpace(url) Then Exit Sub

        ' --- SOMAFM METADATA PROVIDER ---
        If url.Contains("somafm.com") Then
            Dim provider As New SomaFMMetadataProvider()
            Dim np = Await provider.GetNowPlayingAsync(url)
            If Not String.IsNullOrWhiteSpace(np) Then
                If NowPlaying.Text <> np Then
                    NowPlaying.Text = np
                End If
                Exit Sub
            End If
        End If
        ' --------------------------------

        ' --- VLC METADATA FALLBACK ---
        Dim vlc = TryCast(_player, VLCPlayer)
        If vlc Is Nothing Then Exit Sub
        Dim media = vlc.MediaPlayer.Media()
        If media Is Nothing Then Exit Sub
        Try
            Await media.Parse(MediaParseOptions.ParseNetwork)
            Dim np As String = media.Meta(MetadataType.NowPlaying)
            If String.IsNullOrWhiteSpace(np) Then Exit Sub
            'Debug.Print("Polled Stream Metadata: " & np)
            If NowPlaying.Text <> np Then
                NowPlaying.Text = np
            End If
        Catch ex As Exception
        End Try
        ' ------------------------------

    End Sub
    Friend Sub ShowNowPlayingToast(songtext As String)
        If App.Settings.ShowNowPlayingToast AndAlso Not String.IsNullOrWhiteSpace(songtext) Then

            ' Create an isolated copy of the current album art so disposing doesn't crash the Toast or app
            Dim toastImg As Bitmap = Nothing
            If AlbumArt IsNot Nothing AndAlso Not CurrentMediaType = MediaSourceTypes.Stream Then
                Try
                    toastImg = New Bitmap(AlbumArt)
                Catch ex As Exception
                    toastImg = Nothing
                End Try
            End If

            Dim npo As New Skye.UI.ToastOptions With {
                .Title = "Now Playing",
                .Message = songtext,
                .Duration = 6000,
                .BackColor = App.CurrentTheme.BackColor,
                .BorderColor = App.CurrentTheme.ButtonBackColor,
                .ForeColor = App.CurrentTheme.TextColor,
                .TitleFont = App.NowPlayingToastTitleFont,
                .MessageFont = App.NowPlayingToastMessageFont,
                .Location = App.Settings.NowPlayingToastLocation,
                .Image = toastImg
            }
            Skye.UI.Toast.ShowToast(npo)

        End If
    End Sub
    Private Sub RestartMeterCapture()
        ' Limit restart frequency to once every 3 seconds to avoid slamming MMDevice COM objects
        If (DateTime.Now - _lastRestartAttempt).TotalSeconds < 3 Then Return
        _lastRestartAttempt = DateTime.Now

        ' Teardown existing capture synchronously
        If MeterAudioEngine IsNot Nothing Then
            Try
                RemoveHandler MeterAudioEngine.AudioDataProcessed, AddressOf OnMeterDataProcessed
                MeterAudioEngine.Stop()
                MeterAudioEngine.Dispose()
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Stopping Meter Capture: {ex.Message}")
            Finally
                MeterAudioEngine = Nothing
            End Try
        End If

        ' Re-initialize using C# Bridge
        Try
            MeterAudioEngine = New WasapiAudioEngine()
            AddHandler MeterAudioEngine.AudioDataProcessed, AddressOf OnMeterDataProcessed
            MeterAudioEngine.Start()
        Catch ex As System.Runtime.InteropServices.COMException When ex.HResult = &H88890004
            MeterAudioEngine = Nothing
            Skye.Common.Log.Write("WASAPI Meter Capture Delayed: Audio device resetting.")
        Catch ex As Exception
            MeterAudioEngine = Nothing
            Skye.Common.Log.Write($"Failed To Start WASAPI Meter Capture: {ex.Message}")
        End Try
    End Sub
    Friend Sub TogglePlayer()
        ' If MiniPlayer is active, single-click should hide MiniPlayer, not restore Player
        If PlayerIsMiniMode Then
            SetMiniPlayer() ' this exits mini mode (hides MiniPlayer)
            Return
        End If

        ' Normal toggle behavior
        If FrmPlayer.Visible Then
            MinimizeToTray()
        Else
            RestoreFromTray()
        End If
    End Sub
    Friend Sub MinimizeToTray() ' DO NOT CHANGE THIS!! It will break tray minimize behaviour.
        ' Remember the real state (Normal or Maximized)
        If _lastRealState = Nothing AndAlso WindowState = FormWindowState.Normal OrElse WindowState = FormWindowState.Maximized Then
            _lastRealState = WindowState
            'Debug.Print("Captured Real State (MinimizeToTray): " + _lastRealState.ToString)
        End If
        ' If maximized, normalize BEFORE hiding to avoid fullscreen glitch
        If WindowState = FormWindowState.Maximized Then
            WindowState = FormWindowState.Normal
        End If
        Visible = False
    End Sub
    Friend Sub RestoreFromTray() ' DO NOT CHANGE THIS!! It will break tray minimize behaviour.
        Visible = True
        Debug.Print("Restoring Player from Tray, Last State: " & _lastRealState.ToString)
        WindowState = _lastRealState
        _lastRealState = Nothing
        Activate()
    End Sub
    Private Sub EditTags()
        If LVPlaylist.SelectedItems.Count > 0 Then
            Dim paths As New List(Of String)
            For Each lvi As ListViewItem In LVPlaylist.SelectedItems
                Dim path As String = lvi.SubItems(LVPlaylist.Columns("Path").Index).Text
                If App.IsFile(path) Then paths.Add(path)
            Next
            If paths.Count > 0 Then
                App.FrmTagEditor = New TagEditor(paths.ToList)
                Dim result = App.FrmTagEditor.ShowDialog(Me)
                If result = DialogResult.OK AndAlso Not App.Settings.WatcherUpdatePlaylist Then
                    For Each path In paths
                        AddToPlaylistFromPath(path)
                    Next
                    LVPlaylist.Focus()
                End If
            End If
        End If
    End Sub
    Friend Sub ShowPlayMode()
        Select Case App.Settings.PlayMode
            Case PlayModes.None
                MIPlayMode.Text = "Play Once"
            Case PlayModes.Repeat
                MIPlayMode.Text = "Repeat"
            Case PlayModes.Linear
                MIPlayMode.Text = "Play Next"
            Case PlayModes.Random
                MIPlayMode.Text = "Shuffle"
        End Select
    End Sub
    Friend Sub SetTipPlayer()
        Select Case App.Settings.PlayMode
            Case App.PlayModes.None, PlayModes.Repeat
                TipPlayerEX.SetText(BtnPrevious, String.Empty)
                TipPlayerEX.SetText(BtnNext, String.Empty)
            Case App.PlayModes.Linear
                TipPlayerEX.SetText(BtnPrevious, "Previous Song In Playlist")
                TipPlayerEX.SetText(BtnNext, "Next Song In Playlist")
            Case App.PlayModes.Random
                TipPlayerEX.SetText(BtnPrevious, "Previous Song Played")
                TipPlayerEX.SetText(BtnNext, "Next Random Song")
        End Select
        Select Case App.Settings.PlayerPositionShowElapsed
            Case True
                TipPlayerEX.SetText(LblPosition, "Elapsed Time")
            Case False
                TipPlayerEX.SetText(LblPosition, "Time Remaining")
        End Select
    End Sub
    Private Sub ShowStatusMessage(msg As String)
        If App.Settings.PlaylistStatusMessageDisplayTime > 0 Then
            LblPlaylistCount.Text = StrConv(msg, VbStrConv.ProperCase)
            TimerStatus.Interval = App.Settings.PlaylistStatusMessageDisplayTime * 1000
            TimerStatus.Start()
        End If
    End Sub
    Private Sub ResetLblPositionText()
        If _player.HasMedia Then
            If App.Settings.PlayerPositionShowElapsed Then
                LblPosition.Text = "00:00"
            Else
                LblPosition.Text = "-" + FormatDuration(_player.Duration)
            End If
        Else
            LblPosition.ResetText()
        End If
    End Sub
    Private Sub ResetTxtBoxPlaylistSearch()
        If Not TxtBoxPlaylistSearch.Text = PlaylistSearchTitle Then
            TxtBoxPlaylistSearch.Text = PlaylistSearchTitle
            TxtBoxPlaylistSearch.ForeColor = App.CurrentTheme.InactiveSearchTextColor
            ListBoxPlaylistSearch.Visible = False
            ListBoxPlaylistSearch.Items.Clear()
            PlaylistSearchItems.Clear()
            'Debug.Print("Playlist Search Reset")
        End If
    End Sub
    Private Sub SetVolumeToolTip()
        If TipVolume IsNot Nothing Then
            TipVolume?.HideTooltip()
            TipVolume?.Dispose()
            TipVolume = Nothing
        End If

        TipVolume = New Skye.UI.ToolTipEX(components) With {
            .BackColor = App.CurrentTheme.BackColor,
            .ForeColor = App.CurrentTheme.TextColor,
            .BorderColor = App.CurrentTheme.ButtonBackColor,
            .Font = App.TipFont,
            .ShadowAlpha = 0,
            .ShadowThickness = 0,
            .FadeInRate = 0,
            .FadeOutRate = 0,
            .HideDelay = 5000,
            .ShowDelay = 1000
        }
    End Sub
    Private Sub ToggleMaximized()
        Select Case WindowState
            Case FormWindowState.Normal, FormWindowState.Minimized
                WindowState = FormWindowState.Maximized
            Case FormWindowState.Maximized
                WindowState = FormWindowState.Normal
        End Select
    End Sub
    Friend Sub Suspend() 'Called when the user locks the screen or activates the screen saver
        If App.Settings.SuspendOnSessionChange Then
            'Debug.Print("Suspending...")
            UserStopPlay()
            If WindowState = FormWindowState.Normal OrElse WindowState = FormWindowState.Maximized Then
                _lastRealState = WindowState
                'Debug.Print("Captured Real State (Suspend): " + _lastRealState.ToString)
            End If
            If App.Settings.ShowTrayIcon AndAlso App.Settings.MinimizeToTray Then
                MinimizeToTray()
            Else
                Me.WindowState = FormWindowState.Minimized
            End If
            Skye.Common.Log.Write("App Suspended @ " & Now)
        End If
    End Sub
    Private Function BlendColors(foreColor As Color, backColor As Color, percentage As Double) As Color
        ' Clamp percentage between 0.0 and 1.0
        percentage = Math.Max(0.0, Math.Min(1.0, percentage))

        Dim r As Integer = CInt(backColor.R + (CDbl(foreColor.R) - CDbl(backColor.R)) * percentage)
        Dim g As Integer = CInt(backColor.G + (CDbl(foreColor.G) - CDbl(backColor.G)) * percentage)
        Dim b As Integer = CInt(backColor.B + (CDbl(foreColor.B) - CDbl(backColor.B)) * percentage)

        ' Clamp RGB values to valid byte ranges (0 - 255) to prevent OverflowExceptions
        r = Math.Max(0, Math.Min(255, r))
        g = Math.Max(0, Math.Min(255, g))
        b = Math.Max(0, Math.Min(255, b))

        Return Color.FromArgb(255, r, g, b)
    End Function
    Private Sub CheckMove(ByRef location As Point)
        If location.X + Me.Width > My.Computer.Screen.WorkingArea.Right Then location.X = My.Computer.Screen.WorkingArea.Right - Me.Width + App.AdjustScreenBoundsNormalWindow
        If location.Y + Me.Height > My.Computer.Screen.WorkingArea.Bottom Then location.Y = My.Computer.Screen.WorkingArea.Bottom - Me.Height + App.AdjustScreenBoundsNormalWindow
        If location.X < My.Computer.Screen.WorkingArea.Left Then location.X = My.Computer.Screen.WorkingArea.Left - App.AdjustScreenBoundsNormalWindow
        If location.Y < App.AdjustScreenBoundsNormalWindow Then location.Y = My.Computer.Screen.WorkingArea.Top
    End Sub

    ' Playlist
    Friend Sub SetPlaylistSelectorFromSettings()
        _currentPlaylist = App.Settings.Playlists(0)
        RemoveHandler CoBoxPlaylists.SelectedIndexChanged, AddressOf CoBoxPlaylists_SelectedIndexChanged
        CoBoxPlaylists.DataSource = Nothing
        CoBoxPlaylists.DataSource = App.Settings.Playlists
        CoBoxPlaylists.SelectedItem = CurrentPlaylist
        AddHandler CoBoxPlaylists.SelectedIndexChanged, AddressOf CoBoxPlaylists_SelectedIndexChanged
        StopVoice()
        LoadPlaylist()
        ClearPlaylistTitles()
        SetPlaylistSortState()
        RefreshSpeechGrammar()
        InitializeVoice()
    End Sub
    Private Sub SetPlaylistColumns()
        If App.Settings.PlaylistColumns Is Nothing Then Exit Sub
        If App.Settings.PlaylistColumns.Count = 0 Then Exit Sub

        For i = 0 To App.Settings.PlaylistColumns.Count - 1
            Dim info = App.Settings.PlaylistColumns(i)
            LVPlaylist.Columns(i).DisplayIndex = info.DisplayIndex
            LVPlaylist.Columns(i).Width = info.Width
        Next

    End Sub
    Private Sub SavePlaylistColumns()
        If IsLoadingPlaylistColumns Then Exit Sub

        App.Settings.PlaylistColumns.Clear()
        For Each col As ColumnHeader In LVPlaylist.Columns
            Dim info As New ListViewColumnInfo With {
                .DisplayIndex = col.DisplayIndex,
                .Width = col.Width
            }
            App.Settings.PlaylistColumns.Add(info)
        Next

        Dim json As String = ListViewColumnInfo.ToJson(App.Settings.PlaylistColumns)
        Skye.Common.RegistryHelper.SetString("PlaylistColumns", json)
    End Sub
    Private Sub SetPlaylistSortState()

        Dim activePlaylist As String = If(String.IsNullOrWhiteSpace(CurrentPlaylist), "Default", CurrentPlaylist)
        Dim col As Integer = 0
        Dim order As SortOrder = SortOrder.None
        Dim sortState As (Column As Integer, Order As SortOrder)
        If App.Settings.PlaylistSorts.TryGetValue(activePlaylist, sortState) Then
            col = sortState.Column
            order = sortState.Order
        End If
        If col < 0 OrElse col >= LVPlaylist.Columns.Count Then Exit Sub

        Dim header = LVPlaylist.Columns(col)
        Select Case order
            Case SortOrder.Ascending
                header.Text = header.Text.Replace("▼", "").Replace("▲", "") & " ▲"
            Case SortOrder.Descending
                header.Text = header.Text.Replace("▼", "").Replace("▲", "") & " ▼"
            Case SortOrder.None
                header.Text = header.Text.Replace("▼", "").Replace("▲", "")
        End Select

    End Sub
    Private Sub SavePlaylistSortState(columnIndex As Integer, order As SortOrder)
        Dim activePlaylist As String = If(String.IsNullOrWhiteSpace(CurrentPlaylist), "Default", CurrentPlaylist)
        App.Settings.PlaylistSorts(activePlaylist) = (columnIndex, order)
        App.Settings.SaveSortStates()
    End Sub
    Private Sub LoadPlaylist()
        Dim targetPath As String = App.GetPlaylistPath(CurrentPlaylist)
        LVPlaylist.Items.Clear()

        If My.Computer.FileSystem.FileExists(targetPath) Then
            Dim starttime As TimeSpan = My.Computer.Clock.LocalTime.TimeOfDay
            Dim reader As New System.Xml.Serialization.XmlSerializer(GetType(System.Collections.Generic.List(Of App.PlaylistTrackType)))
            Dim file As New IO.FileStream(targetPath, IO.FileMode.Open)
            Dim items As System.Collections.Generic.List(Of App.PlaylistTrackType)
            Try
                items = DirectCast(reader.Deserialize(file), System.Collections.Generic.List(Of App.PlaylistTrackType))
                For Each item As App.PlaylistTrackType In items
                    Dim lvi As ListViewItem
                    lvi = CreateListviewItem()
                    lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = item.Title
                    lvi.SubItems(LVPlaylist.Columns("Path").Index).Text = item.Path
                    lvi.SubItems("Excluded").Text = item.Excluded.ToString()
                    GetHistory(lvi, item.Path)
                    LVPlaylist.Items.Add(lvi)
                    lvi = Nothing
                Next
            Catch
                items = Nothing
            End Try
            file.Close()
            file.Dispose()
            reader = Nothing
            If items Is Nothing Then
                Skye.Common.Log.Write("Playlist Not Loaded: File not valid (" + targetPath + ")")
            Else
                items.Clear()
                items = Nothing
                Skye.Common.Log.Write("Playlist Loaded (" + Skye.Common.GenerateLogTime(starttime, My.Computer.Clock.LocalTime.TimeOfDay, True) + ")")
            End If
        Else
            'Skye.Common.Log.Write("Playlist Not Loaded: File does not exist (" + targetPath + ")")
        End If

        SetPlaylistStatus()
    End Sub
    Private Sub SavePlaylist()
        Dim targetPath As String = App.GetPlaylistPath(CurrentPlaylist)

        If LVPlaylist.Items.Count = 0 Then
            If My.Computer.FileSystem.FileExists(targetPath) Then My.Computer.FileSystem.DeleteFile(targetPath)
        Else
            Dim starttime As TimeSpan = My.Computer.Clock.LocalTime.TimeOfDay
            Dim items As New System.Collections.Generic.List(Of App.PlaylistTrackType)
            For Each plitem As ListViewItem In LVPlaylist.Items
                Dim isExcluded As Boolean = False
                If plitem.SubItems("Excluded") IsNot Nothing Then
                    Boolean.TryParse(plitem.SubItems("Excluded").Text, isExcluded)
                End If
                Dim newitem As New App.PlaylistTrackType With {
                    .Title = plitem.SubItems(LVPlaylist.Columns("Title").Index).Text,
                    .Path = plitem.SubItems(LVPlaylist.Columns("Path").Index).Text,
                    .Excluded = isExcluded}
                items.Add(newitem)
                newitem = Nothing
            Next
            Dim writer As New System.Xml.Serialization.XmlSerializer(GetType(System.Collections.Generic.List(Of App.PlaylistTrackType)))
            If Not My.Computer.FileSystem.DirectoryExists(App.UserPath) Then
                My.Computer.FileSystem.CreateDirectory(App.UserPath)
            End If
            Dim file As New System.IO.StreamWriter(targetPath)
            writer.Serialize(file, items)
            file.Close()
            file.Dispose()
            writer = Nothing
            items.Clear()
            items = Nothing
            Skye.Common.Log.Write("Playlist Saved (" + Skye.Common.GenerateLogTime(starttime, My.Computer.Clock.LocalTime.TimeOfDay, True) + ")")
        End If
    End Sub
    Private Sub MarkPlaylistDirty()
        _playlistDirty = True

        ' Reset the timer countdown on every edit
        TimerPlaylistAutoSave.Stop()
        TimerPlaylistAutoSave.Start()
    End Sub
    Friend Sub OpenPlaylist()
        Dim ext As String
        Dim filename As String

        'Build filter string from format interface
        Dim allExtensions As New List(Of String)
        Dim filterParts As New List(Of String)
        For Each fmt In App.PlaylistIO.Formats
            ext = fmt.FileExtension.TrimStart("."c).ToLower()
            allExtensions.Add($"*.{ext}")
            filterParts.Add($"{fmt.Name} (*.{ext})|*.{ext}")
        Next

        'Insert "All Supported Types" at the top
        Dim allSupported = $"All Supported Types ({String.Join(", ", allExtensions)})|{String.Join(";", allExtensions)}"
        filterParts.Insert(0, allSupported)

        'Create and show dialog
        Using ofd As New OpenFileDialog With {
                .Filter = String.Join("|", filterParts),
                .Title = "Import Playlist",
                .Multiselect = False,
                .CheckFileExists = True,
                .FilterIndex = 1} ' ✅ Default to "All Supported Types"    
            If ofd.ShowDialog() <> DialogResult.OK Then Exit Sub
            filename = ofd.FileName
        End Using

        'Import Playlist
        MergePlaylistFromFile(filename)

    End Sub
    Private Sub MergePlaylistFromFile(filename As String)

        'Detect format by extension
        Dim ext = IO.Path.GetExtension(filename).TrimStart("."c).ToLower()
        Dim format = App.PlaylistIO.Formats.FirstOrDefault(Function(f) f.FileExtension.TrimStart("."c).ToLower() = ext)
        If format Is Nothing Then
            ShowStatusMessage("Unsupported Playlist Format")
            Exit Sub
        End If

        'Import
        Try
            Dim items = format.Import(filename)
            For Each item In items
                Dim path = NormalizeUrl(item.Path.TrimEnd("/"c))
                Dim lvi As ListViewItem = Nothing
                If LVPlaylist.Items.Count > 0 Then lvi = LVPlaylist.FindItemWithText(item.Path, True, 0)
                If lvi Is Nothing Then 'Create new Playlist entry
                    lvi = CreateListviewItem()
                    lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = item.Title
                    lvi.SubItems(LVPlaylist.Columns("Path").Index).Text = path
                    Dim isstream As Boolean = App.IsUrl(path)
                    App.AddToHistoryFromPlaylist(path, isstream)
                    GetHistory(lvi, path)
                    If LVPlaylist.SelectedItems.Count > 0 Then
                        LVPlaylist.Items.Insert(LVPlaylist.SelectedItems(0).Index, lvi)
                    Else
                        LVPlaylist.Items.Add(lvi)
                    End If
                    'Debug.Print("MergePlaylistFromFile isstream = " & isstream.ToString)
                Else 'Update existing Playlist entry
                    If String.IsNullOrWhiteSpace(item.Title) Then
                        lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = IO.Path.GetFileNameWithoutExtension(path)
                        If App.VideoExtensionDictionary.ContainsKey(IO.Path.GetExtension(path)) Then lvi.SubItems(LVPlaylist.Columns("Title").Index).Text += App.Settings.PlaylistVideoIdentifier
                    Else
                        lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = item.Title
                    End If
                End If
            Next
            ShowStatusMessage("Playlist Loaded Successfully (" & items.Count.ToString & ")")
            Skye.Common.Log.Write("Imported Playlist from " & filename)
            RaiseEvent PlaylistChanged()
        Catch ex As Exception
            ShowStatusMessage("Error Loading Playlist")
            Skye.Common.Log.Write("Error Importing Playlist from " & filename & vbCr & ex.Message)
        End Try

        format = Nothing
    End Sub
    Private Sub SavePlaylistAs()
        Dim ext As String
        Dim filename As String

        'Build filter string from your format interface
        Dim filterParts As New List(Of String)
        For Each fmt In App.PlaylistIO.Formats
            ext = fmt.FileExtension.TrimStart("."c).ToLower()
            filterParts.Add($"{fmt.Name} (*.{ext})|*.{ext}")
        Next

        'Create and show dialog
        Using sfd As New SaveFileDialog With {
                .Filter = String.Join("|", filterParts),
                .Title = "Save Playlist As...",
                .AddExtension = True,
                .OverwritePrompt = True,
                .DefaultExt = App.PlaylistIO.Formats(1).FileExtension.TrimStart("."c),
                .FilterIndex = 2}
            If sfd.ShowDialog() <> DialogResult.OK Then Exit Sub
            filename = sfd.FileName
        End Using

        'Detect format by extension
        ext = IO.Path.GetExtension(filename).TrimStart("."c).ToLower()
        Dim format = App.PlaylistIO.Formats.FirstOrDefault(Function(f) f.FileExtension.TrimStart("."c).ToLower() = ext)
        If format Is Nothing Then
            ShowStatusMessage("Unsupported Playlist Format")
            Exit Sub
        End If

        'Build playlist items
        Dim titleCol = LVPlaylist.Columns.Cast(Of ColumnHeader)().FirstOrDefault(Function(c) c.Text = "Title")
        Dim pathCol = LVPlaylist.Columns.Cast(Of ColumnHeader)().FirstOrDefault(Function(c) c.Text = "Path")
        Dim titleIdx As Integer = If(titleCol IsNot Nothing, titleCol.Index, 0)
        Dim pathIdx As Integer = If(pathCol IsNot Nothing, pathCol.Index, 1)
        Dim items = LVPlaylist.Items.Cast(Of ListViewItem)().
            Where(Function(lvi)
                      Dim exSub = lvi.SubItems("Excluded")
                      Return exSub Is Nothing OrElse exSub.Text <> "True"
                  End Function).
            Select(Function(lvi) New PlaylistItemType With {
                .Title = If(lvi.SubItems.Count > titleIdx, lvi.SubItems(titleIdx).Text, lvi.Text),
                .Path = If(lvi.SubItems.Count > pathIdx, lvi.SubItems(pathIdx).Text, String.Empty)
            }).ToList()

        'Export
        If LVPlaylist.Items.Count = 0 Then
            ShowStatusMessage("Playlist is Empty, Nothing to Save")
            Exit Sub
        End If
        Try
            format.Export(filename, items)
            ShowStatusMessage("Playlist Successfully Saved")
            Skye.Common.Log.Write("Exported Playlist to " & filename)
        Catch ex As Exception
            ShowStatusMessage("Error Saving Playlist")
            Skye.Common.Log.Write("Error Exporting Playlist to " & filename & vbCr & ex.Message)
        End Try

        format = Nothing
    End Sub
    Friend Sub OpenURL()
        Dim frmAddStream As New PlayerAddStream
        Dim uriresult As Uri = Nothing
        If Clipboard.ContainsText Then
            frmAddStream.NewStream.Path = Clipboard.GetText
            If Not Uri.TryCreate(frmAddStream.NewStream.Path, UriKind.Absolute, uriresult) Then
                frmAddStream.NewStream.Path = String.Empty
            End If
        End If
        frmAddStream.ShowDialog(Me)
        If frmAddStream.DialogResult = DialogResult.OK Then
            If Uri.TryCreate(frmAddStream.NewStream.Path, UriKind.Absolute, uriresult) Then
                Dim newstream As String = frmAddStream.NewStream.Path.TrimEnd("/"c)
                newstream = NormalizeUrl(newstream)
                'Add to History
                App.AddToHistoryFromPlaylist(newstream, True)
                'Add to Playlist
                AddToPlaylistFromLibrary(frmAddStream.NewStream.Title, newstream)
                LVPlaylist.SelectedIndices.Clear()
                LVPlaylist.SelectedIndices.Add(LVPlaylist.FindItemWithText(frmAddStream.NewStream.Title).Index)
                RaiseEvent PlaylistChanged()
                'Play Stream
                PlayStream(newstream)
                'Debug.Print("New Stream Added (" + newstream + ")")
            Else
                'Debug.Print("Invalid Stream")
                Skye.Common.Log.Write("Invalid Stream, New Stream Not Added")
            End If
        Else
            'Debug.Print("Add Stream Cancelled")
        End If
    End Sub
    Private Sub AddToPlaylistFromFile()
        Dim ofd As New OpenFileDialog With {
            .Title = "Select Media File(s)",
            .Filter = "All Files|*.*",
            .Multiselect = True}
        Dim result As DialogResult = ofd.ShowDialog(Me)
        If result = DialogResult.OK AndAlso ofd.FileNames.Length > 0 Then
            Dim lvi As ListViewItem = Nothing
            For x = 0 To ofd.FileNames.Length - 1
                If LVPlaylist.Items.Count > 0 Then lvi = LVPlaylist.FindItemWithText(ofd.FileNames(x), True, 0)
                If LVPlaylist.Items.Count = 0 OrElse lvi Is Nothing Then
                    'Create New Playlist Entry
                    If App.ExtensionDictionary.ContainsKey(Path.GetExtension(ofd.FileNames(x))) Then
                        lvi = CreateListviewItem()
                        lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = App.FormatPlaylistTitle(ofd.FileNames(x))
                        lvi.SubItems(LVPlaylist.Columns("Path").Index).Text = ofd.FileNames(x)
                        App.AddToHistoryFromPlaylist(ofd.FileNames(x))
                        GetHistory(lvi, ofd.FileNames(x))
                        If LVPlaylist.SelectedItems.Count = 0 Then
                            LVPlaylist.Items.Add(lvi)
                        Else
                            LVPlaylist.ListViewItemSorter = Nothing
                            ClearPlaylistTitles()
                            LVPlaylist.Items.Insert(LVPlaylist.SelectedItems(0).Index, lvi)
                        End If
                    End If
                Else
                    'Update Playlist Entry
                    lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = App.FormatPlaylistTitle(ofd.FileNames(x))
                    LVPlaylist.Items.RemoveAt(lvi.Index)
                    If LVPlaylist.SelectedItems.Count = 0 Then
                        LVPlaylist.Items.Add(lvi)
                    Else
                        LVPlaylist.ListViewItemSorter = Nothing
                        ClearPlaylistTitles()
                        LVPlaylist.Items.Insert(LVPlaylist.SelectedItems(0).Index, lvi)
                    End If
                End If
            Next
            RaiseEvent PlaylistChanged()
            lvi = Nothing
        End If
        SetPlaylistStatus()
        ofd.Dispose()
    End Sub
    Private Sub AddToPlaylistFromPath(path As String)
        Dim lvi As ListViewItem
        If LVPlaylist.Items.Count > 0 Then
            lvi = LVPlaylist.FindItemWithText(path, True, 0)
            If lvi IsNot Nothing Then LVPlaylist.Items.Remove(lvi)
        End If
        lvi = CreateListviewItem()
        lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = App.FormatPlaylistTitle(path)
        lvi.SubItems(LVPlaylist.Columns("Path").Index).Text = path
        GetHistory(lvi, path)
        ClearPlaylistTitles()
        LVPlaylist.ListViewItemSorter = Nothing
        If LVPlaylist.SelectedItems.Count = 0 Then
            LVPlaylist.Items.Add(lvi)
        Else
            LVPlaylist.Items.Insert(LVPlaylist.SelectedItems(0).Index, lvi)
        End If
        SetPlaylistStatus()
        lvi = Nothing
    End Sub
    Friend Sub AddToPlaylistFromLibrary(title As String, filename As String)
        Dim lvi As ListViewItem
        If LVPlaylist.Items.Count > 0 Then
            lvi = LVPlaylist.FindItemWithText(filename, True, 0)
            If lvi IsNot Nothing Then LVPlaylist.Items.Remove(lvi)
        End If
        lvi = CreateListviewItem()
        lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = title
        lvi.SubItems(LVPlaylist.Columns("Path").Index).Text = filename
        GetHistory(lvi, filename)
        ClearPlaylistTitles()
        LVPlaylist.ListViewItemSorter = Nothing
        If LVPlaylist.SelectedItems.Count = 0 Then
            LVPlaylist.Items.Add(lvi)
        Else
            LVPlaylist.Items.Insert(LVPlaylist.SelectedItems(0).Index, lvi)
        End If
        SetPlaylistStatus()
        lvi = Nothing
        'RaiseEvent PlaylistChanged()
    End Sub
    Friend Sub AddToPlaylistFromDirectory(title As String, stream As String)
        Dim realUrl As String = NormalizeUrl(stream)

        Dim lvi As ListViewItem = Nothing
        If LVPlaylist.Items.Count > 0 Then lvi = LVPlaylist.FindItemWithText(realUrl, True, 0)
        If lvi Is Nothing Then
            lvi = CreateListviewItem()
            App.AddToHistoryFromPlaylist(realUrl, True)
            GetHistory(lvi, realUrl)
        Else
            LVPlaylist.Items.Remove(lvi)
            lvi = CreateListviewItem()
            GetHistory(lvi, realUrl)
        End If
        lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = title
        lvi.SubItems(LVPlaylist.Columns("Path").Index).Text = realUrl
        ClearPlaylistTitles()
        LVPlaylist.ListViewItemSorter = Nothing
        If LVPlaylist.SelectedItems.Count = 0 Then
            LVPlaylist.Items.Add(lvi)
        Else
            LVPlaylist.Items.Insert(LVPlaylist.SelectedItems(0).Index, lvi)
        End If
        SetPlaylistStatus()

    End Sub
    Friend Sub AddToPlaylistFromHistory(items As List(Of String))
        Dim addedcount As Integer = 0
        LVPlaylist.BeginUpdate()
        For Each item As String In items
            Dim existingitem As ListViewItem = Nothing
            If LVPlaylist.Items.Count > 0 Then existingitem = LVPlaylist.FindItemWithText(item, True, 0)
            If existingitem Is Nothing Then
                Dim newlvi As ListViewItem = CreateListviewItem()
                newlvi.SubItems(LVPlaylist.Columns("Title").Index).Text = App.FormatPlaylistTitle(item)
                newlvi.SubItems(LVPlaylist.Columns("Path").Index).Text = item
                GetHistory(newlvi, item)
                ClearPlaylistTitles()
                LVPlaylist.ListViewItemSorter = Nothing
                If LVPlaylist.SelectedItems.Count = 0 Then
                    LVPlaylist.Items.Add(newlvi)
                Else
                    LVPlaylist.Items.Insert(LVPlaylist.SelectedItems(0).Index, newlvi)
                End If
                addedcount += 1
                SetPlaylistStatus()
            End If
        Next
        LVPlaylist.EndUpdate()
        ShowStatusMessage("Added " & addedcount.ToString("N0") & If(addedcount = 1, " song", " songs") & " to playlist")
    End Sub
    Private Sub QueueFromPlaylist()
        If LVPlaylist.SelectedItems.Count > 0 Then
            QueuePath(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
        End If
    End Sub
    Private Sub PlaylistRemoveItems()
        If LVPlaylist.SelectedItems.Count > 0 Then
            If LVPlaylist.SelectedItems.Count = LVPlaylist.Items.Count Then
                LVPlaylist.Items.Clear()
            Else
                LVPlaylist.Enabled = False
                For Each item As ListViewItem In LVPlaylist.SelectedItems
                    If App.Settings.PlayMode = App.PlayModes.Random Then
                        RandomHistory.Remove(item.SubItems(LVPlaylist.Columns("Path").Index).Text)
                    End If
                    item.Remove()
                Next
                LVPlaylist.Enabled = True
                SetPlaylistStatus()
                If LVPlaylist.Items.Count = 0 Then ClearPlaylistTitles()
                If RandomHistoryIndex > RandomHistory.Count - 1 Then RandomHistoryIndex = RandomHistory.Count - 1
            End If
            RaiseEvent PlaylistChanged()
        End If
    End Sub
    Friend Sub RemoveFromPlaylistFromLibrary(filename As String)
        If LVPlaylist.Items.Count > 0 Then
            Dim lvi As ListViewItem
            lvi = LVPlaylist.FindItemWithText(filename, True, 0)
            If lvi IsNot Nothing Then
                LVPlaylist.Items.Remove(lvi)
                'RaiseEvent PlaylistChanged()
            End If
            SetPlaylistStatus()
        End If
    End Sub
    Private Sub GetHistory(ByRef lvi As ListViewItem, path As String)
        Dim s As App.Song = App.History.Find(Function(p) p.Path = path)
        If s IsNot Nothing AndAlso Not String.IsNullOrEmpty(s.Path) Then
            If s.Rating > 0 Then lvi.SubItems(LVPlaylist.Columns("Rating").Index).Text = New String("★"c, s.Rating)
            lvi.SubItems(LVPlaylist.Columns("PlayCount").Index).Text = s.PlayCount.ToString()
            If Not s.LastPlayed = Nothing Then
                lvi.SubItems(LVPlaylist.Columns("LastPlayed").Index).Text = s.LastPlayed.ToString()
            End If
            If Not s.FirstPlayed = Nothing Then
                lvi.SubItems(LVPlaylist.Columns("FirstPlayed").Index).Text = s.FirstPlayed.ToString()
            End If
            If Not s.Added = Nothing Then
                lvi.SubItems(LVPlaylist.Columns("Added").Index).Text = s.Added.ToString()
            End If
        End If
    End Sub
    Friend Sub UpdateHistoryInPlaylist(path As String)
        Dim lvi As ListViewItem
        Try
            lvi = LVPlaylist.FindItemWithText(path, True, 0)
        Catch
            lvi = Nothing
        End Try
        If lvi IsNot Nothing Then
            GetHistory(lvi, path)
            'Debug.Print("Updated History in Playlist for " + path)
        End If
    End Sub
    Private Sub RandomHistoryAdd(songorstream As String)
        If App.Settings.PlayMode = App.PlayModes.Random AndAlso LVPlaylist.FindItemWithText(songorstream, True, 0) IsNot Nothing Then
            If RandomHistory.FindIndex(Function(p) p = songorstream) < 0 Then
                App.UpdateRandomHistory(songorstream)
            Else
                'Debug.Print("Not Adding " + songorstream + " to Random History, Already Exists")
            End If
        Else
            'Debug.Print("Not Adding " + songorstream + " to Random History, Song Not Found In Playlist or Not In Random PlayMode")
        End If
    End Sub
    Friend Sub AddToRandomHistory(songorstream As String)
        If App.Settings.PlayMode = App.PlayModes.Random Then
            RandomHistory.Add(songorstream)
            RandomHistoryIndex = RandomHistory.Count
            'Debug.Print("Added " + songorstream + " to Random History")
        End If
    End Sub
    Private Function NormalizeUrl(url As String) As String
        Try
            Dim u = New Uri(url)

            ' If port is default (80 for http, 443 for https), remove it
            If (u.Scheme = "http" AndAlso u.Port = 80) OrElse (u.Scheme = "https" AndAlso u.Port = 443) Then
                Dim builder As New UriBuilder(u) With {.Port = -1} ' remove port
                Return builder.Uri.ToString()
            End If

            Return url
        Catch
            Return url
        End Try
    End Function
    Friend Sub RandomHistoryClear()
        RandomHistory.Clear()
    End Sub
    Friend Sub PrunePlaylist()

        Debug.Print("Pruning Playlist..." + LVPlaylist.Items.Count.ToString + " total playlist items...")

        'Find files that don't exist
        Dim prunelist As New System.Collections.Generic.List(Of String)
        For index As Integer = 0 To LVPlaylist.Items.Count - 1
            If Not App.IsStream(LVPlaylist.Items(index).SubItems(1).Text) AndAlso Not My.Computer.FileSystem.FileExists(LVPlaylist.Items(index).SubItems(1).Text) Then
                prunelist.Add(LVPlaylist.Items(index).SubItems(1).Text)
            End If
        Next

        Debug.Print("Pruning History..." + prunelist.Count.ToString + " items found...")

        'Prune History
        For Each s As String In prunelist
            Debug.Print(s)
            LVPlaylist.Items.RemoveAt(LVPlaylist.FindItemWithText(s, True, 0).Index)
        Next
        Debug.Print("Playlist Pruned (" + prunelist.Count.ToString + ")")
        Debug.Print("Pruning Playlist Complete..." + LVPlaylist.Items.Count.ToString + " total playlist items.")
        Skye.Common.Log.Write("Playlist Pruned (" + prunelist.Count.ToString + ")")

        prunelist = Nothing
        SetPlaylistStatus()

    End Sub
    Private Sub SetPlaylistToolTip()
        If TipPlaylist IsNot Nothing Then
            TipPlaylist?.HideTooltip()
            TipPlaylist?.Dispose()
            TipPlaylist = Nothing
        End If

        TipPlaylist = New Skye.UI.ToolTipEX(components) With {
            .BackColor = App.CurrentTheme.BackColor,
            .ForeColor = App.CurrentTheme.TextColor,
            .BorderColor = App.CurrentTheme.ButtonBackColor,
            .Font = App.TipFont,
            .ShadowAlpha = 0,
            .ShadowThickness = 0,
            .BorderThickness = 1,
            .FadeInRate = 0,
            .FadeOutRate = 0,
            .HideDelay = 1000000,
            .ShowDelay = 1000
        }
    End Sub
    Friend Sub SetPlaylistStatus()
        LblPlaylistCount.ResetText()

        Dim streamIndicator As String = ""
        If App.Settings.EnableAudioStreaming Then
            Dim clientCount As Integer = LiveAudioServer.ConnectedClientCount
            If PlayState = PlayStates.Stopped Then
                streamIndicator = "○ Stream Idle"
            Else
                Select Case _currentStreamState
                    Case StreamingState.Listening
                        If clientCount > 0 Then
                            streamIndicator = $"● Stream Live ({clientCount} listener" & If(clientCount = 1, "", "s") & ")"
                        Else
                            streamIndicator = "● Stream Ready"
                        End If
                    Case StreamingState.Stopped
                        streamIndicator = "○ Stream Idle"
                    Case StreamingState.Error
                        streamIndicator = "✕ Stream Error"
                End Select
            End If
        End If

        Dim counts As String = LVPlaylist.Items.Count.ToString
        counts += If(LVPlaylist.Items.Count = 1, " Song, ", " Songs, ")
        counts += LVPlaylist.SelectedItems.Count.ToString + " Selected"
        counts += ", " + Queue.Count.ToString + " Queued"

        LblPlaylistCount.Text = If(App.Settings.EnableAudioStreaming, streamIndicator & "  |  ", "") & counts
    End Sub
    Private Sub ClearPlaylistTitles()
        PlaylistTitleSort = SortOrder.None
        PlaylistPathSort = SortOrder.None
        PlaylistRatingSort = SortOrder.None
        PlaylistPlayCountSort = SortOrder.None
        PlaylistLastPlayedSort = SortOrder.None
        PlaylistFirstPlayedSort = SortOrder.None
        PlaylistAddedSort = SortOrder.None
        LVPlaylist.Columns(LVPlaylist.Columns("Title").Index).Text = "Title"
        LVPlaylist.Columns(LVPlaylist.Columns("Path").Index).Text = "Path"
        LVPlaylist.Columns(LVPlaylist.Columns("Rating").Index).Text = "Rating"
        LVPlaylist.Columns(LVPlaylist.Columns("PlayCount").Index).Text = "Plays"
        LVPlaylist.Columns(LVPlaylist.Columns("LastPlayed").Index).Text = "Last Played"
        LVPlaylist.Columns(LVPlaylist.Columns("FirstPlayed").Index).Text = "First Played"
        LVPlaylist.Columns(LVPlaylist.Columns("Added").Index).Text = "Added"
    End Sub
    Private Sub EnsurePlaylistItemIsVisible(index As Integer)
        If CMPlaylist.Visible Then CMPlaylist.Close()
        App.EnsureVisibleCentered(LVPlaylist, index)
        LVPlaylist.SelectedIndices.Clear()
        LVPlaylist.SelectedIndices.Add(index)
        LVPlaylist.Items(index).Focused = True
    End Sub
    Private Function CreateListviewItem() As ListViewItem
        Dim lvi As New ListViewItem    'Title
        lvi.SubItems.Add(String.Empty) 'Path
        lvi.SubItems.Add(String.Empty) 'Rating
        lvi.SubItems.Add(String.Empty) 'PlayCount
        lvi.SubItems.Add(String.Empty) 'LastPlayed
        lvi.SubItems.Add(String.Empty) 'FirstPlayed
        lvi.SubItems.Add(String.Empty) 'Added

        Dim subEx As New ListViewItem.ListViewSubItem(lvi, "False") With {
            .Name = "Excluded"
        }
        lvi.SubItems.Add(subEx)

        lvi.UseItemStyleForSubItems = False
        lvi.SubItems(LVPlaylist.Columns("Title").Index).Font = App.PlaylistBoldFont
        Return lvi
    End Function
    Private Function ClearPlaylistSorts(currentsort As SortOrder) As SortOrder
        ClearPlaylistTitles()
        Return currentsort
    End Function
    Friend Function GetPlaylistTitleByPath(path As String) As String
        Dim titleIndex As Integer = LVPlaylist.Columns("Title").Index
        Dim pathIndex As Integer = LVPlaylist.Columns("Path").Index

        For Each item As ListViewItem In LVPlaylist.Items
            If String.Equals(item.SubItems(pathIndex).Text, path, StringComparison.OrdinalIgnoreCase) Then
                Return item.SubItems(titleIndex).Text
            End If
        Next

        Return Nothing
    End Function

    ' Queue
    Friend Sub QueuePath(path As String)
        Queue.Add(path)
        SetPlaylistStatus()
    End Sub
    Friend Sub RemoveFromQueue(path As String)
        Queue.Remove(path)
        SetPlaylistStatus()
    End Sub
    Friend Sub RemoveFromQueue(index As Integer)
        Queue.RemoveAt(index)
        SetPlaylistStatus()
    End Sub
    Friend Sub PruneQueue()
        Dim count As Integer = 0
        Dim removelist As New System.Collections.Generic.List(Of String)
        For Each item As String In Queue
            If LVPlaylist.FindItemWithText(item, True, 0) Is Nothing Then
                count += 1
                removelist.Add(item)
            End If
        Next
        For Each item As String In removelist
            Queue.Remove(item)
        Next
        SetPlaylistStatus()
        Skye.Common.Log.Write("Queue Pruned (" + count.ToString + ")")
    End Sub
    Private Sub PlayQueued()
        If Queue.Count > 0 Then
            SystemStopPlay()
            If App.IsStream(Queue(0)) Then
                PlayStream(Queue(0))
            Else
                PlayFile(Queue(0), "PlayQueued")
            End If
            Dim item As ListViewItem = Nothing
            If LVPlaylist.Items.Count > 0 Then item = LVPlaylist.FindItemWithText(Queue(0), True, 0)
            If item IsNot Nothing Then EnsurePlaylistItemIsVisible(item.Index)
            Queue.RemoveAt(0)
            SetPlaylistStatus()
            'TimerShowMedia.Start()
        End If
    End Sub

    ' Player
    Private Sub InitVLCPlayer()
        ' Dispose old player if it exists
        If _player IsNot Nothing Then
            Try
                RemoveHandler _player.PlaybackStarted, AddressOf OnPlaybackStarted
                RemoveHandler _player.PlaybackEnded, AddressOf OnPlaybackEnded
                _player.Stop()
                Dim vlccurrent = TryCast(_player, VLCPlayer)
                vlccurrent?.Dispose()
            Catch
            End Try
            _player = Nothing
        End If
        'Debug.Print("old disposed")
        ' Create new VLCPlayer
        Dim vlc = New VLCPlayer(Me)
        _player = vlc
        'Debug.Print("new created")
        ' Attach to viewer
        VLCViewer.MediaPlayer = vlc.MediaPlayer

        ' Re‑wire events
        AddHandler vlc.PlaybackStarted, AddressOf OnPlaybackStarted
        AddHandler vlc.PlaybackEnded, AddressOf OnPlaybackEnded

        ' Restore volume (or from settings)
        App.SetSystemVolume(BtnVolume.VolumePercent)

    End Sub
    Friend Sub SwitchAudioOutputEngine()
        ' 1. Capture playing state before tearing down
        Dim currentPath As String = _player?.Path
        Dim currentPos As Double = If(_player IsNot Nothing AndAlso _player.HasMedia, _player.Position, 0)
        Dim wasPlaying As Boolean = False
        Dim currentVlc = TryCast(_player, VLCPlayer)
        If currentVlc IsNot Nothing AndAlso currentVlc.MediaPlayer IsNot Nothing Then
            wasPlaying = currentVlc.MediaPlayer.IsPlaying
        End If
        ' 2. Re-initialize the player engine cleanly
        InitVLCPlayer()
        ' 3. Restore track state and timestamp if a track was loaded
        If Not String.IsNullOrEmpty(currentPath) Then
            _player.Play(currentPath)
            If currentPos > 0 Then
                _player.Position = currentPos
            End If
            ' Keep it paused if it wasn't actively playing when switched
            If Not wasPlaying Then
                _player.Pause()
            End If
        End If
    End Sub
    Friend Sub TogglePlay()
        If _player.HasMedia Then
            If PlayState = PlayStates.Playing Then
                _player.Pause()
                OnPause()
            Else
                _player.Play()
                '''OnPlay()
            End If
        Else
            If LVPlaylist.Items.Count > 0 Then
                If LVPlaylist.SelectedItems.Count = 0 Then LVPlaylist.Items(0).Selected = True
                PlayFromPlaylist()
            End If
        End If
        LVPlaylist.Focus()
    End Sub
    Friend Sub UserStopPlay()
        App.StopAudioStreaming()
        SystemStopPlay()
    End Sub
    Private Sub SystemStopPlay()
        If _player.HasMedia Then
            _player.Stop()
            OnStop()
        End If
    End Sub
    Private Sub PlayStream(url As String)
        If Not String.IsNullOrEmpty(url) Then
            CurrentMediaType = App.MediaSourceTypes.Stream
            Try
                _player.Play(New Uri(url))
                '''OnPlay()
                TrackBarPosition.Enabled = False
                TrackBarPosition.Value = 0
                Skye.Common.Log.Write("Playing " + url + " (PlayStream)")
                RandomHistoryAdd(url)
            Catch
                Skye.Common.Log.Write("Cannot Play Stream, Invalid URL: " + url)
            End Try
        End If
    End Sub
    Private Sub PlayFile(path As String, source As String)
        If Not String.IsNullOrEmpty(path) Then
            CurrentMediaType = App.MediaSourceTypes.File
            Try
                _player.Play(path)
                '''OnPlay()
                If Not My.Computer.FileSystem.FileExists(path) Then
                    LblPosition.Text = String.Empty
                    LblDuration.Text = String.Empty
                End If
                Skye.Common.Log.Write("Playing " + path + " (" + source + ")")
                RandomHistoryAdd(path)
            Catch
                Skye.Common.Log.Write("Cannot Play File, Invalid Path: " + path + " (" + source + ")")
            End Try
        End If
    End Sub
    Private Sub PlayFromPlaylist()
        If LVPlaylist.SelectedItems.Count > 0 Then
            LyricsOff()
            SystemStopPlay()
            If App.IsStream(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text) Then
                PlayStream(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
            Else
                PlayFile(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text, "PlayFromPlaylist")
            End If
        End If
    End Sub
    Friend Sub PlayFromLibrary(title As String, filename As String)
        LyricsOff()
        Dim existingitem As ListViewItem = Nothing
        If LVPlaylist.Items.Count > 0 Then LVPlaylist.FindItemWithText(filename, True, 0)
        If existingitem Is Nothing Then
            Dim lvi As ListViewItem
            lvi = CreateListviewItem()
            lvi.SubItems(LVPlaylist.Columns("Title").Index).Text = title
            lvi.SubItems(LVPlaylist.Columns("Path").Index).Text = filename
            LVPlaylist.ListViewItemSorter = Nothing
            GetHistory(lvi, filename)
            ClearPlaylistTitles()
            If LVPlaylist.SelectedItems.Count = 0 OrElse LVPlaylist.SelectedItems(0).Index = LVPlaylist.Items.Count - 1 Then
                LVPlaylist.Items.Add(lvi)
            Else
                LVPlaylist.Items.Insert(LVPlaylist.SelectedItems(0).Index + 1, lvi)
            End If
            SetPlaylistStatus()
            lvi = Nothing
            RaiseEvent PlaylistChanged()
        Else
            If Not existingitem.SubItems(LVPlaylist.Columns("Title").Index).Text = title Then
                Dim i As Integer = existingitem.Index
                existingitem.SubItems(LVPlaylist.Columns("Title").Index).Text = title
                LVPlaylist.Items.RemoveAt(i)
                LVPlaylist.Items.Insert(i, existingitem)
            End If
            EnsurePlaylistItemIsVisible(existingitem.Index)
        End If
        SystemStopPlay()
        PlayFile(filename, "PlayFromLibrary")
    End Sub
    Friend Sub PlayFromDirectory(title As String, stream As String)
        LyricsOff()
        Dim realUrl As String = NormalizeUrl(stream)
        Dim existingitem As ListViewItem = Nothing
        If LVPlaylist.Items.Count > 0 Then existingitem = LVPlaylist.FindItemWithText(realUrl, True, 0)
        If existingitem Is Nothing Then
            AddToPlaylistFromDirectory(title, realUrl)
        Else
            EnsurePlaylistItemIsVisible(existingitem.Index)
        End If
        SystemStopPlay()
        PlayStream(realUrl)
    End Sub
    Friend Sub PlayFromCompanion(path As String)
        If Not String.IsNullOrWhiteSpace(path) Then
            LyricsOff()
            SystemStopPlay()
            If App.IsUrl(path) Then
                path = NormalizeUrl(path)
                PlayStream(path)
            Else
                PlayFile(path, "PlayFromCompanion")
            End If
            Dim item As ListViewItem
            Try
                item = LVPlaylist.FindItemWithText(path, True, 0)
                If item IsNot Nothing Then
                    LVPlaylist.SelectedItems.Clear()
                    item.Selected = True
                    App.EnsureVisibleCentered(LVPlaylist, item.Index)
                End If
            Catch
            End Try
        End If
    End Sub
    Friend Sub SeekToSecondsFromCompanion(sec As Integer)
        If _player Is Nothing Then Exit Sub
        TrackBarPosition.Value = sec * TrackBarScale
        _player.Position = sec
        If PlayState = PlayStates.Paused Then TogglePlay()
    End Sub
    Friend Sub PlayPrevious()
        SystemStopPlay()
        LyricsOff()
        Select Case App.Settings.PlayMode
            Case PlayModes.Repeat
                'TimerShowMedia.Start()

            Case PlayModes.Linear
                If LVPlaylist.Items.Count > 0 Then

                    ' Quick check: stop if ALL items are excluded
                    Dim hasPlayableItem As Boolean = False
                    For Each lvi As ListViewItem In LVPlaylist.Items
                        If Not IsExcluded(lvi) Then
                            hasPlayableItem = True
                            Exit For
                        End If
                    Next
                    If Not hasPlayableItem Then Exit Sub

                    ' Locate currently playing or selected item
                    Dim item As ListViewItem
                    If LVPlaylist.SelectedItems.Count > 0 Then
                        item = LVPlaylist.FindItemWithText(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
                    Else
                        If _player.Path Is Nothing OrElse _player.Path = String.Empty Then
                            item = Nothing
                        Else
                            item = LVPlaylist.FindItemWithText(_player.Path, True, 0)
                        End If
                    End If

                    ' Calculate previous index and scan backward past any excluded tracks
                    Dim newindex As Integer = If(item Is Nothing, LVPlaylist.Items.Count - 1, item.Index - 1)
                    If newindex < 0 Then newindex = LVPlaylist.Items.Count - 1
                    Dim scannedCount As Integer = 0
                    While IsExcluded(LVPlaylist.Items(newindex)) AndAlso scannedCount < LVPlaylist.Items.Count
                        newindex -= 1
                        If newindex < 0 Then newindex = LVPlaylist.Items.Count - 1
                        scannedCount += 1
                    End While

                    ' Play the resolved track
                    Dim path As String = LVPlaylist.Items(newindex).SubItems(LVPlaylist.Columns("Path").Index).Text
                    If App.IsStream(path) Then
                        PlayStream(path)
                    Else
                        PlayFile(path, "PlayPreviousLinear")
                    End If

                    EnsurePlaylistItemIsVisible(newindex)
                    'TimerShowMedia.Start()
                End If

            Case PlayModes.Random
                If RandomHistory.Count = 0 OrElse LVPlaylist.Items.Count = 0 Then Exit Select

                ' Move back in history
                RandomHistoryIndex -= 1
                If RandomHistoryIndex < 0 Then
                    RandomHistoryIndex = RandomHistory.Count - 1
                End If

                ' If the selected history item matches the current playing file, step back one more
                If RandomHistory.Item(RandomHistoryIndex) = _player.Path AndAlso RandomHistory.Count > 1 Then
                    RandomHistoryIndex -= 1
                    If RandomHistoryIndex < 0 Then
                        RandomHistoryIndex = RandomHistory.Count - 1
                    End If
                End If

                ' Find and play the item
                Dim targetPath As String = RandomHistory.Item(RandomHistoryIndex)
                Dim item As ListViewItem = LVPlaylist.FindItemWithText(targetPath, True, 0)
                If item IsNot Nothing Then
                    Dim pathColumnIndex As Integer = LVPlaylist.Columns("Path").Index
                    Dim mediaPath As String = item.SubItems(pathColumnIndex).Text

                    If App.IsStream(mediaPath) Then
                        PlayStream(mediaPath)
                    Else
                        PlayFile(mediaPath, "PlayPreviousRandom")
                    End If

                    EnsurePlaylistItemIsVisible(item.Index)
                End If

        End Select
    End Sub
    Friend Sub PlayNext()
        SystemStopPlay()
        LyricsOff()
        Select Case App.Settings.PlayMode
            Case PlayModes.Repeat
                TogglePlay()
                'TimerShowMedia.Start()
            Case PlayModes.Linear
                If Queue.Count > 0 Then
                    PlayQueued()
                Else
                    If LVPlaylist.Items.Count > 0 Then
                        ' 1. Quick check: stop if ALL items are excluded
                        Dim hasPlayableItem As Boolean = False
                        For Each lvi As ListViewItem In LVPlaylist.Items
                            If Not IsExcluded(lvi) Then
                                hasPlayableItem = True
                                Exit For
                            End If
                        Next
                        If Not hasPlayableItem Then Exit Sub

                        Dim item As ListViewItem
                        If LVPlaylist.SelectedItems.Count > 0 Then
                            item = LVPlaylist.FindItemWithText(LVPlaylist.SelectedItems(0).SubItems(LVPlaylist.Columns("Path").Index).Text)
                        Else
                            If _player.Path Is Nothing OrElse _player.Path = String.Empty Then
                                item = Nothing
                            Else
                                item = LVPlaylist.FindItemWithText(_player.Path, True, 0)
                            End If
                        End If

                        ' 2. Calculate next index and scan forward past any excluded tracks
                        Dim newindex As Integer = If(item Is Nothing, 0, item.Index + 1)
                        If newindex >= LVPlaylist.Items.Count Then newindex = 0

                        Dim scannedCount As Integer = 0
                        While IsExcluded(LVPlaylist.Items(newindex)) AndAlso scannedCount < LVPlaylist.Items.Count
                            newindex += 1
                            If newindex >= LVPlaylist.Items.Count Then newindex = 0
                            scannedCount += 1
                        End While

                        ' Play the resolved track
                        Dim path As String = LVPlaylist.Items(newindex).SubItems(LVPlaylist.Columns("Path").Index).Text
                        If App.IsStream(path) Then
                            PlayStream(path)
                        Else
                            PlayFile(path, "PlayNextLinear")
                        End If

                        EnsurePlaylistItemIsVisible(newindex)
                        'TimerShowMedia.Start()
                    End If
                End If
            Case PlayModes.Random
                If Queue.Count > 0 Then
                    PlayQueued()
                Else
                    If LVPlaylist.Items.Count > 0 Then
                        ' 1. Quick check: stop if ALL items are excluded
                        Dim hasPlayableItem As Boolean = False
                        For Each lvi As ListViewItem In LVPlaylist.Items
                            If Not IsExcluded(lvi) Then
                                hasPlayableItem = True
                                Exit For
                            End If
                        Next
                        If Not hasPlayableItem Then Exit Sub

                        If RandomHistoryFull() Then RandomHistory.Clear()
                        Dim newindex As Integer

                        If LVPlaylist.Items.Count = 1 Then
                            newindex = 0
                        Else
                            Dim attempts As Integer = 0
                            Dim maxAttempts As Integer = LVPlaylist.Items.Count * 2
                            Do
                                newindex = Skye.Common.GetRandom(0, LVPlaylist.Items.Count - 1)
                                Dim targetItem As ListViewItem = LVPlaylist.Items(newindex)
                                Dim path = targetItem.SubItems(LVPlaylist.Columns("Path").Index).Text

                                ' Candidate is valid if it is NOT excluded AND NOT in recent random history
                                If Not IsExcluded(targetItem) AndAlso Not RandomHistory.Contains(path) Then
                                    Exit Do
                                End If

                                attempts += 1
                                If attempts >= maxAttempts Then
                                    RandomHistory.Clear()
                                    ' Fall back to linear scan for first valid non-excluded item
                                    For i As Integer = 0 To LVPlaylist.Items.Count - 1
                                        If Not IsExcluded(LVPlaylist.Items(i)) Then
                                            newindex = i
                                            Exit For
                                        End If
                                    Next
                                    Exit Do
                                End If
                            Loop
                        End If

                        Dim finalPath As String = LVPlaylist.Items(newindex).SubItems(LVPlaylist.Columns("Path").Index).Text
                        If App.IsStream(finalPath) Then
                            PlayStream(finalPath)
                        Else
                            PlayFile(finalPath, "PlayNextRandom")
                        End If

                        EnsurePlaylistItemIsVisible(newindex)
                        'TimerShowMedia.Start()
                    End If
                End If
        End Select
    End Sub
    Private Sub OnPlay()
        ' 🧠 Playback lifecycle is sensitive:
        ' - LibVLC creates/destroys native windows asynchronously
        ' - UI transitions (fullscreen, hooks) must be marshaled and timed carefully
        ' - Avoid cross-thread reparenting or teardown collisions

        PlayState = PlayStates.Playing
        App.StartAudioStreaming()
        SetPlaylistStatus()

        'Update The Histories
        UpdateHistory(_player.Path.TrimEnd("/"c)) 'Trimming is needed for uniformity.
        If PausedAt IsNot Nothing Then
            Dim pausedDuration = DateTime.Now - PausedAt.Value
            TotalPausedDuration += pausedDuration
            PausedAt = Nothing
            'Debug.Print("Resumed, total paused: " & TotalPausedDuration.TotalSeconds & "s")
        End If
        If App.SongPlayData.StartPlayTime = DateTime.MinValue Then 'Because of OnPlay happening on seek.
            App.SongPlayData.Path = _player.Path.TrimEnd("/"c)
            'Debug.Print("showing Play Data Path: " & App.SongPlayData.Path)
            App.SongPlayData.StartPlayTime = Now
        End If

        BtnPlay.Image = App.CurrentTheme.PlayerPause
        If App.FrmMiniPlayer IsNot Nothing Then App.FrmMiniPlayer.SetPlayState()
        TrackBarPosition.Maximum = CInt(_player.Duration * TrackBarScale)
        If Not TrackBarPosition.Enabled AndAlso Not CurrentMediaType = App.MediaSourceTypes.Stream Then TrackBarPosition.Enabled = True
        ShowPosition()
        HasLyrics = False
        HasLyricsSynced = False
        TimerStreamMeta.Stop()
        Select Case CurrentMediaType
            Case App.MediaSourceTypes.AudioCD
                ' not implemented
            Case App.MediaSourceTypes.Stream
                Dim path As String = _player.Path.TrimEnd("/"c)
                Dim lvi As ListViewItem = Nothing
                If LVPlaylist.Items.Count > 0 Then lvi = LVPlaylist.FindItemWithText(path, True, 0)
                If lvi Is Nothing Then
                    PlaylistCurrentText = IO.Path.GetFileNameWithoutExtension(_player.Path)
                Else
                    PlaylistCurrentText = lvi.Text
                End If
                TimerStreamMeta.Start()
            Case App.MediaSourceTypes.File
                Dim lvi As ListViewItem = Nothing
                If LVPlaylist.Items.Count > 0 Then lvi = LVPlaylist.FindItemWithText(_player.Path, True, 0)
                If lvi Is Nothing Then
                    PlaylistCurrentText = Path.GetFileNameWithoutExtension(_player.Path)
                Else
                    PlaylistCurrentText = lvi.Text
                End If
                LoadLyrics(_player.Path)
        End Select
        NowPlaying.Text = PlaylistCurrentText

        TimerShowMedia.Start()

    End Sub
    Private Sub OnPause()
        PlayState = PlayStates.Paused
        'Debug.Print("OnPause")
        If PausedAt Is Nothing Then
            PausedAt = DateTime.Now
            'Debug.Print("Paused at: " & PausedAt.ToString())
        End If
        BtnPlay.Image = App.CurrentTheme.PlayerPlay
        If App.FrmMiniPlayer IsNot Nothing Then App.FrmMiniPlayer.SetPlayState()
        App.BroadcastNowPlaying()
    End Sub
    Private Sub OnStop()
        PlayState = PlayStates.Stopped
        'Debug.Print("OnStop")
        TimerStreamMeta.Stop()
        App.StopHistoryUpdates()

        'Save Song Play Data and reset
        If PausedAt IsNot Nothing Then
            Dim finalPause = DateTime.Now - PausedAt.Value
            TotalPausedDuration += finalPause
            PausedAt = Nothing
            'Debug.Print("Final pause added: total paused: " & TotalPausedDuration.TotalSeconds & "s")
        End If
        App.SongPlayData.StopPlayTime = Now
        If App.SongPlayData.IsValid Then App.LogPlayHistory(App.SongPlayData.Path, App.SongPlayData.StartPlayTime, App.SongPlayData.StopPlayTime, CInt((App.SongPlayData.StopPlayTime - App.SongPlayData.StartPlayTime - TotalPausedDuration).TotalSeconds), App.SongPlayData.PlayTrigger)
        Debug.Print("LOGGING PLAY: " + App.SongPlayData.Path + " | " + App.SongPlayData.IsValid.ToString + " | " + App.SongPlayData.StartPlayTime.ToString + " - " + App.SongPlayData.StopPlayTime.ToString + " | Trigger: " + App.SongPlayData.PlayTrigger.ToString)
        App.SongPlayData = New App.PlayData
        TotalPausedDuration = TimeSpan.Zero
        If AutoNext Then
            Select Case App.Settings.PlayMode
                Case App.PlayModes.Repeat
                    App.SongPlayData.PlayTrigger = App.PlayTriggers.Repeat
                Case App.PlayModes.Linear
                    App.SongPlayData.PlayTrigger = App.PlayTriggers.Linear
                Case App.PlayModes.Random
                    App.SongPlayData.PlayTrigger = App.PlayTriggers.Random
            End Select
            AutoNext = False
        Else
            App.SongPlayData.PlayTrigger = App.PlayTriggers.Manual
        End If

        BtnPlay.Image = App.CurrentTheme.PlayerPlay
        TrackBarPosition.Value = 0
        TrackBarPosition.Enabled = False
        DBEXLeft.Value = 0
        DBEXRight.Value = 0
        DBEXVertLeft.Value = 0
        DBEXVertRight.Value = 0
        ResetLblPositionText()
        If FullScreen Then FullScreen = False
        VLCViewer.Visible = False
        App.BroadcastNowPlaying()

    End Sub
    Private Sub ShowPosition()
        Try
            If App.Settings.PlayerPositionShowElapsed Then
                LblPosition.Text = FormatPosition(_player.Position)
            Else
                If CurrentMediaType = App.MediaSourceTypes.Stream AndAlso _player.Duration = 0 Then
                    LblPosition.Text = "00:00"
                Else
                    LblPosition.Text = FormatPosition(_player.Duration - _player.Position)
                End If
            End If
            If Not CurrentMediaType = App.MediaSourceTypes.Stream Then TrackBarPosition.Value = CInt(_player.Position * TrackBarScale)
            RaiseEvent PositionChanged(CInt(Math.Round(_player.Position)), CInt(Math.Round(_player.Duration)), CurrentMediaType = App.MediaSourceTypes.Stream)
        Catch
            TrackBarPosition.Value = 0
            LblPosition.Text = "00:00"
            RaiseEvent PositionChanged(0, 0, CurrentMediaType = App.MediaSourceTypes.Stream)
        End Try
    End Sub
    Friend Sub UpdatePosition(ByVal forward As Boolean, Optional ByVal seconds As Byte = 20)
        If _player.HasMedia AndAlso PlayState = PlayStates.Playing Then
            If forward Then
                If _player.Position + seconds > _player.Duration Then
                    _player.Position = _player.Duration
                Else
                    _player.Position += seconds
                End If
            Else
                If _player.Position <= seconds Then
                    _player.Position = 0
                Else
                    _player.Position -= seconds
                End If
            End If
            ShowPosition()
            App.BroadcastNowPlaying()
            LVPlaylist.Focus()
        End If
    End Sub
    Private Sub VideoSetSize()
        If _player IsNot Nothing AndAlso _player.HasMedia AndAlso App.VideoExtensionDictionary.ContainsKey(Path.GetExtension(_player.Path)) Then
            If _player.VideoHeight / _player.VideoWidth > PanelMedia.Height / PanelMedia.Width Then
                'Height > Width, Set Height then Get Width, then Set Centers
                VLCViewer.Width = VideoGetWidth(PanelMedia.Height)
                VLCViewer.Height = PanelMedia.Height
                VLCViewer.Left = CInt(PanelMedia.Right - ((PanelMedia.Right - PanelMedia.Left) / 2) - ((VLCViewer.Right - VLCViewer.Left) / 2))
                VLCViewer.Top = CInt(PanelMedia.Bottom - ((PanelMedia.Bottom - PanelMedia.Top) / 2) - ((VLCViewer.Bottom - VLCViewer.Top) / 2))
            Else
                'Width > Height, Set Width then Get Height, then Set Centers
                VLCViewer.Width = PanelMedia.Width
                VLCViewer.Height = VideoGetHeight(PanelMedia.Width)
                VLCViewer.Left = CInt(PanelMedia.Right - ((PanelMedia.Right - PanelMedia.Left) / 2) - ((VLCViewer.Right - VLCViewer.Left) / 2))
                VLCViewer.Top = CInt(PanelMedia.Bottom - ((PanelMedia.Bottom - PanelMedia.Top) / 2) - ((VLCViewer.Bottom - VLCViewer.Top) / 2))
            End If
        End If
    End Sub
    Friend Sub ShowMedia()
        If _player Is Nothing OrElse Not _player.HasMedia Then
            ApplyDisplayMode(DisplayMode.None, Nothing)
            Exit Sub
        End If

        Dim isStream As Boolean = (CurrentMediaType = App.MediaSourceTypes.Stream)
        Dim ext As String = Path.GetExtension(_player.Path)
        Dim isAudio As Boolean = App.AudioExtensionDictionary.ContainsKey(ext)
        Dim isVideo As Boolean = App.VideoExtensionDictionary.ContainsKey(ext)
        Dim tlfile As TagLib.File = Nothing
        If isAudio AndAlso Not isStream Then
            Try
                tlfile = TagLib.File.Create(_player.Path)
            Catch
                tlfile = Nothing
            End Try
        End If
        Dim hasAlbumArt As Boolean = (tlfile IsNot Nothing AndAlso tlfile.Tag.Pictures IsNot Nothing AndAlso tlfile.Tag.Pictures.Length > 0)
        If hasAlbumArt Then
            Try
                Dim picbytes = tlfile.Tag.Pictures(0).Data.Data
                Using ms As New IO.MemoryStream(picbytes)
                    Using tmpimg As Image = Image.FromStream(ms)
                        AlbumArt = CType(tmpimg.Clone, Image)
                    End Using
                End Using
            Catch ex As Exception
                AlbumArt = Nothing
                Skye.Common.Log.Write("Error loading album art for Companion Server: " & ex.Message)
            End Try
        Else
            AlbumArt = Nothing
        End If

        Dim mode As DisplayMode
        If Visualizer Then
            mode = DisplayMode.Visualizer
        ElseIf Lyrics AndAlso Not isStream Then
            mode = DisplayMode.Lyrics
        ElseIf isVideo AndAlso App.PlayerIsMiniMode Then
            mode = DisplayMode.Visualizer
        ElseIf isVideo Then
            mode = DisplayMode.Video
        ElseIf isAudio AndAlso hasAlbumArt Then
            mode = DisplayMode.AlbumArt
        Else
            mode = DisplayMode.Visualizer
        End If
        ApplyDisplayMode(mode, tlfile)

    End Sub
    Private Sub ApplyDisplayMode(mode As DisplayMode, tlfile As TagLib.File)

        ' Check if we are transitioning from AlbumArt -> AlbumArt while an image is loaded
        Dim shouldFade As Boolean = (_lastDisplayMode = DisplayMode.AlbumArt AndAlso
                                 mode = DisplayMode.AlbumArt AndAlso
                                 PicBoxAlbumArt.Image IsNot Nothing)

        ' Reset non-album art controls (only reset image if NOT fading)
        If Not shouldFade Then
            PicBoxAlbumArt.Visible = False
            If PicBoxAlbumArt.Image IsNot Nothing Then
                PicBoxAlbumArt.Image.Dispose()
                PicBoxAlbumArt.Image = Nothing
            End If
        End If

        DBEXVertLeft.Visible = False
        DBEXVertRight.Visible = False
        DBEXVertLeft.Value = 0
        DBEXVertRight.Value = 0
        RTBLyrics.Visible = False
        VLCViewer.Visible = False
        PanelVisualizer.Visible = False
        VisualizerEngine?.Stop()
        App.FrmMiniPlayer?.SetAlbumArt(Nothing)

        Select Case mode
            Case DisplayMode.Lyrics
                If WindowState = FormWindowState.Maximized Then
                    RTBLyrics.Font = New Font(RTBLyrics.Font.FontFamily, 20, FontStyle.Regular)
                Else
                    RTBLyrics.Font = New Font(RTBLyrics.Font.FontFamily, 12, FontStyle.Regular)
                End If

                If HasLyricsSynced Then
                    RTBLyrics.Lines = LyricsSynced.Select(Function(l) l.Text).ToArray()
                Else
                    RTBLyrics.Text = LyricsText
                End If

                RTBLyrics.SetAlignment(HorizontalAlignment.Center)
                RTBLyrics.Visible = True
            Case DisplayMode.AlbumArt
                Try
                    If AlbumArtIndex > tlfile.Tag.Pictures.Count - 1 Then AlbumArtIndex = 0
                    Dim picbytes = tlfile.Tag.Pictures(AlbumArtIndex).Data.Data
                    Using ms As New IO.MemoryStream(picbytes)
                        Using tmp As Image = Image.FromStream(ms)
                            Using newImg As New Bitmap(tmp) ' Detached bitmap copy
                                If shouldFade Then
                                    PicBoxAlbumArt.SetImageWithFade(newImg)
                                Else
                                    PicBoxAlbumArt.Image = New Bitmap(newImg)
                                End If
                                PicBoxAlbumArt.Visible = True
                                App.FrmMiniPlayer?.SetAlbumArt(New Bitmap(newImg))
                                AlbumArtCount = CByte(tlfile.Tag.Pictures.Count)
                                PicBoxAlbumArt.BadgeCount = AlbumArtCount
                                If App.Settings.PlayerMetersShowVertical Then
                                    DBEXVertLeft.Parent = PicBoxAlbumArt
                                    DBEXVertRight.Parent = PicBoxAlbumArt
                                    DBEXVertLeft.Location = New Point(0, 0)
                                    DBEXVertLeft.Height = PicBoxAlbumArt.ClientSize.Height
                                    DBEXVertRight.Location = New Point(PicBoxAlbumArt.ClientSize.Width - DBEXVertRight.Width, 0)
                                    DBEXVertRight.Height = PicBoxAlbumArt.ClientSize.Height
                                    DBEXVertLeft.Visible = True
                                    DBEXVertRight.Visible = True
                                    DBEXVertLeft.BringToFront()
                                    DBEXVertRight.BringToFront()
                                End If
                            End Using
                        End Using
                    End Using
                Catch ex As Exception
                    Skye.Common.Log.Write("Error loading album art: " & ex.Message)
                    PicBoxAlbumArt.Visible = False
                    App.FrmMiniPlayer?.SetAlbumArt(Nothing)
                End Try
            Case DisplayMode.Video
                VideoSetSize()
                VLCViewer.Visible = True
                App.FrmMiniPlayer?.SetAlbumArt(Nothing)
            Case DisplayMode.Visualizer
                VisualizerHost.Activate(App.Settings.Visualizer)
                VisualizerEngine?.Start()
                PanelVisualizer.Visible = True
                PanelVisualizer.BringToFront()
            Case DisplayMode.None
                ' Everything stays hidden
        End Select

        _lastDisplayMode = mode
        MILyrics.Visible = HasLyrics

    End Sub
    Friend Sub SetPlayerVolume(volumepercent As Integer)
        If _player IsNot Nothing Then
            Dim maxVol As Integer = If(App.Settings.AudioOutputModule = App.AudioOutputModuleTypes.DirectSound, 150, 100)
            _player.Volume = Math.Max(0, Math.Min(maxVol, volumepercent))
        End If
    End Sub
    Friend Sub EnforcePlayerVolume()
        If BtnVolume.VolumePercent > 100 Then
            BtnVolume.VolumePercent = 100
            App.SetSystemVolume(100)
        End If
    End Sub
    Friend Function GetDurationSeconds() As Integer
        If _player Is Nothing Then Return 0
        Return CInt(_player.Duration)
    End Function

    ' Meters
    Friend Sub SetTimerMeter()
        TimerMeter.Stop()
        DBEXLeft.Visible = False
        DBEXRight.Visible = False
        DBEXLeft.Value = 0
        DBEXRight.Value = 0
        DBEXVertLeft.Visible = False
        DBEXVertRight.Visible = False
        DBEXVertLeft.Value = 0
        DBEXVertRight.Value = 0
        If App.Settings.PlayerMetersShowHorizontal Or App.Settings.PlayerMetersShowVertical Then TimerMeter.Start()
        If App.Settings.PlayerMetersShowHorizontal Then
            DBEXLeft.Visible = True
            DBEXRight.Visible = True
        End If
    End Sub

    ' FullScreen
    Private Sub SetFullScreen()
        ' ⚠️ Handle with care: this method re-parents VLCViewer between forms.
        ' Must only be called from UI thread — use BeginInvoke if needed.
        ' Avoid calling during LibVLC teardown (e.g. OnPlaybackEnded).
        ' Reparenting while VLCViewer's native window is invalid causes hangs.

        If Me.InvokeRequired Then
            Me.BeginInvoke(New MethodInvoker(AddressOf SetFullScreen))
            Return
        End If

        If FullScreen Then
            LyricsOff()
            VisualizerOff()
            ShowMedia()
            If frmFullScreen Is Nothing Then

                'Save original parent and bounds
                fullscreenOriginalParent = VLCViewer.Parent
                fullscreenOriginalBounds = VLCViewer.Bounds

                'Create fullscreen host form
                frmFullScreen = New FullScreen With {
                    .FormBorderStyle = FormBorderStyle.None,
                    .WindowState = FormWindowState.Maximized,
                    .BackColor = Color.Black,
                    .TopMost = True,
                    .KeyPreview = True} 'So ESC is caught

                'Handle ESC key
                AddHandler frmFullScreen.KeyDown, AddressOf FullScreen_KeyDown

                'Reparent the VideoView into the fullscreen form
                frmFullScreen.Controls.Add(VLCViewer)
                VLCViewer.Dock = DockStyle.Fill

                frmFullScreen.Show()
                frmFullScreen.Focus()

            End If
        Else
            If frmFullScreen IsNot Nothing Then

                'Reparent the VideoView back to original parent
                If VLCViewer.IsHandleCreated AndAlso Not VLCViewer.IsDisposed Then
                    frmFullScreen.Controls.Remove(VLCViewer)
                    fullscreenOriginalParent.Controls.Add(VLCViewer)
                    VLCViewer.Dock = DockStyle.None
                    VLCViewer.Bounds = fullscreenOriginalBounds
                End If

                'Dispose of fullscreen form
                frmFullScreen.Close()
                frmFullScreen.Dispose()
                frmFullScreen = Nothing

            End If
        End If

    End Sub
    Private Sub FullScreen_KeyDown(sender As Object, e As KeyEventArgs)
        If e.KeyCode = Keys.Escape OrElse e.KeyCode = Keys.F OrElse e.KeyCode = Keys.F11 Then FullScreen = False
    End Sub

    ' Lryics
    Private Sub LoadLyrics(songPath As String)
        LyricsText = String.Empty
        LyricsSynced = Nothing
        LastLyricsIndex = -1

        Dim lrcPath = IO.Path.ChangeExtension(songPath, ".lrc")
        Dim txtPath = IO.Path.ChangeExtension(songPath, ".txt")

        '1. Try LRC file
        If IO.File.Exists(lrcPath) Then
            Dim lyrics As String = IO.File.ReadAllText(lrcPath)
            LyricsText = ExtractPlainLyrics(lyrics)
            LyricsSynced = ParseLRC(lyrics)
            HasLyrics = True
            HasLyricsSynced = True
            'Debug.Print("Loaded Synced Lyrics from " + lrcPath)
            Exit Sub
        End If

        '2. Try TXT file
        If IO.File.Exists(txtPath) Then
            LyricsText = IO.File.ReadAllText(txtPath)
            HasLyrics = True
            'Debug.Print("Loaded Lyrics from " + txtPath)
            Exit Sub
        End If

        '3. Try metadata
        Try
            Using f = TagLib.File.Create(songPath)
                If Not String.IsNullOrEmpty(f.Tag.Lyrics) Then
                    LyricsText = f.Tag.Lyrics
                    HasLyrics = True
                    'Debug.Print("Loaded Lyrics from metadata for " + songPath)
                End If
            End Using
        Catch ex As Exception
            'Debug.Print("Error loading lyrics from metadata for " + songPath + vbCr + ex.Message)
        End Try
    End Sub
    Private Function ParseLRC(lrcContent As String) As List(Of TimedLyric)
        Dim result As New List(Of TimedLyric)
        'Regex now matches ALL [mm:ss.xx] tags in a line
        Dim rx As New System.Text.RegularExpressions.Regex("\[(\d{2}):(\d{2})\.(\d{2})\]")

        For Each line In lrcContent.Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries)
            'Find all timestamps in this line
            Dim matches = rx.Matches(line)
            If matches.Count > 0 Then
                'The lyric text is whatever comes after the last timestamp
                Dim lyric = line.Substring(matches(matches.Count - 1).Index + matches(matches.Count - 1).Length).Trim()

                For Each m As System.Text.RegularExpressions.Match In matches
                    Dim minutes = Integer.Parse(m.Groups(1).Value)
                    Dim seconds = Integer.Parse(m.Groups(2).Value)
                    Dim hundredths = Integer.Parse(m.Groups(3).Value)

                    'hundredths → milliseconds
                    Dim ts = New TimeSpan(0, 0, minutes, seconds, hundredths * 10)
                    result.Add(New TimedLyric With {.Time = ts, .Text = lyric})
                Next
            End If
        Next

        result.Sort(Function(a, b) a.Time.CompareTo(b.Time))
        Return result
    End Function
    Private Function ExtractPlainLyrics(lrcContent As String) As String
        Dim lines As New List(Of String)

        For Each line In lrcContent.Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries)
            ' Remove all [mm:ss.xx] tags
            Dim plain = System.Text.RegularExpressions.Regex.Replace(line, "\[[0-9:\.]+\]", "").Trim()
            If plain.Length > 0 Then
                lines.Add(plain)
            End If
        Next

        Return String.Join(Environment.NewLine, lines)
    End Function
    Private Sub LyricsOn()
        If Not Lyrics Then
            Lyrics = True
            VisualizerOff()
            MILyrics.BackColor = Skye.WinAPI.GetSystemColor(Skye.WinAPI.COLOR_HIGHLIGHT)
        End If
    End Sub
    Friend Sub LyricsOff()
        If Lyrics Then
            Lyrics = False
            MILyrics.BackColor = Color.Transparent
        End If
    End Sub

    ' Companion Server
    Friend Function BuildNowPlayingMessage() As String
        Try
            Dim state As String = PlayState.ToString
            Dim currentTitle As String = NowPlaying.Text
            Dim path As String = If(_player?.HasMedia, _player.Path.TrimEnd("/"c), "")
            Dim title As String = ""
            Dim lvi As ListViewItem = LVPlaylist.FindItemWithText(path, True, 0)
            If lvi IsNot Nothing Then
                title = lvi.SubItems(LVPlaylist.Columns("Title").Index).Text
            End If
            Dim duration As Integer = SafeSeconds(_player.Duration)
            Dim position As Integer = SafeSeconds(_player.Position)
            ' ARTWORK NORMALIZATION
            Dim artworkBase64 As String = ""
            If AlbumArt IsNot Nothing Then
                artworkBase64 = NormalizeArtwork(AlbumArt)
            End If

            Return String.Join("|", {
                "NOWPLAYING",
                state,
                currentTitle,
                title,
                path,
                duration.ToString(),
                position.ToString(),
                artworkBase64
            })
        Catch ex As Exception
            Skye.Common.Log.Write("BuildNowPlayingMessage Error: " & ex.Message)
            Return "NOWPLAYING|ERROR"
        End Try
    End Function
    Friend Sub BuildPlaylistJson()
        Dim items As New List(Of App.CompanionPlaylistItem)

        For Each li As ListViewItem In LVPlaylist.Items
            items.Add(New App.CompanionPlaylistItem With {
                .Title = li.SubItems(LVPlaylist.Columns("Title").Index).Text,
                .Path = li.SubItems(LVPlaylist.Columns("Path").Index).Text
            })
            'Debug.Print("Added to Playlist JSON: " + li.SubItems(LVPlaylist.Columns("Title").Index).Text + " (" + li.SubItems(LVPlaylist.Columns("Path").Index).Text + ")")
        Next

        App._playlistJson = System.Text.Json.JsonSerializer.Serialize(items)
        'Debug.Print(App._playlistJson)

    End Sub
    Private Function SafeSeconds(value As Double) As Integer
        If Double.IsNaN(value) OrElse Double.IsInfinity(value) OrElse value < 0 Then Return 0

        Return CInt(Math.Floor(value))
    End Function
    Private Function NormalizeArtwork(src As Image) As String
        If src Is Nothing Then Return ""

        Const maxSize As Integer = 1024
        Dim w As Integer = src.Width
        Dim h As Integer = src.Height
        Dim scale As Double = Math.Min(maxSize / w, maxSize / h)
        If scale > 1 Then scale = 1 ' Don't upscale
        Dim newW As Integer = CInt(w * scale)
        Dim newH As Integer = CInt(h * scale)

        Using bmp As New Bitmap(newW, newH)
            Using g As Graphics = Graphics.FromImage(bmp)
                g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                g.DrawImage(src, 0, 0, newW, newH)
            End Using
            Using ms As New MemoryStream()
                Dim enc = Imaging.ImageCodecInfo.GetImageEncoders().First(Function(c) c.FormatID = Imaging.ImageFormat.Jpeg.Guid)
                Dim ep As New Imaging.EncoderParameters(1)
                ep.Param(0) = New Imaging.EncoderParameter(Imaging.Encoder.Quality, 85L)

                bmp.Save(ms, enc, ep)
                Return Convert.ToBase64String(ms.ToArray())
            End Using
        End Using
    End Function

    ' Themes
    Private Sub SetAccentColor(Optional force As Boolean = False)
        Dim accent As Color = App.GetAccentColor()
        If CurrentAccentColor <> accent OrElse force Then
            CurrentAccentColor = accent
            SuspendLayout()
            SetActiveTitleBarColor()
            If App.CurrentTheme.IsAccent Then
                BackColor = CurrentAccentColor
                RTBLyrics.BackColor = CurrentAccentColor
                TrackBarPosition.TrackBarGradientStart = CurrentAccentColor
                TrackBarPosition.TrackBarGradientEnd = CurrentAccentColor
            End If
            ResumeLayout()
            'Debug.Print("Player Accent Color Set")
            Skye.WinAPI.RedrawWindow(Me.Handle, IntPtr.Zero, IntPtr.Zero, Skye.WinAPI.RDW_INVALIDATE Or Skye.WinAPI.RDW_ERASE Or Skye.WinAPI.RDW_FRAME Or Skye.WinAPI.RDW_ALLCHILDREN Or Skye.WinAPI.RDW_UPDATENOW)
            'Debug.Print("Player Repainted")
        End If
    End Sub
    Private Sub SetActiveTitleBarColor()
        If IsFocused Then
            If App.CurrentTheme.IsAccent Then
                If CurrentAccentColor <> Nothing Then
                    MenuPlayer.BackColor = CurrentAccentColor
                    TxtBoxPlaylistSearch.BackColor = CurrentAccentColor
                End If
            Else
                MenuPlayer.BackColor = App.CurrentTheme.BackColor
                TxtBoxPlaylistSearch.BackColor = App.CurrentTheme.BackColor
            End If
            CoBoxPlaylists.BackColor = App.CurrentTheme.BackColor
        End If
    End Sub
    Private Sub SetInactiveTitleBarColor()
        If Not IsFocused Then
            MenuPlayer.BackColor = App.CurrentTheme.InactiveTitleBarColor
            TxtBoxPlaylistSearch.BackColor = App.CurrentTheme.InactiveTitleBarColor
            CoBoxPlaylists.BackColor = App.CurrentTheme.InactiveTitleBarColor
        End If
    End Sub
    Private Sub SetTheme()
        SuspendLayout()
        If App.CurrentTheme.IsAccent Then
            LblPlaylistCount.ForeColor = App.CurrentTheme.AccentTextColor
            LblDuration.ForeColor = App.CurrentTheme.AccentTextColor
            LblPosition.ForeColor = App.CurrentTheme.AccentTextColor
            RTBLyrics.ForeColor = App.CurrentTheme.AccentTextColor
            LblMedia.ForeColor = App.CurrentTheme.AccentTextColor
        Else
            BackColor = App.CurrentTheme.BackColor
            TrackBarPosition.TrackBarGradientStart = App.CurrentTheme.BackColor
            TrackBarPosition.TrackBarGradientEnd = App.CurrentTheme.BackColor
            LblPlaylistCount.ForeColor = App.CurrentTheme.TextColor
            LblDuration.ForeColor = App.CurrentTheme.TextColor
            LblPosition.ForeColor = App.CurrentTheme.TextColor
            RTBLyrics.BackColor = App.CurrentTheme.BackColor
            RTBLyrics.ForeColor = App.CurrentTheme.TextColor
            LblMedia.ForeColor = App.CurrentTheme.TextColor
        End If
        LVPlaylist.BackColor = App.CurrentTheme.BackColor
        LVPlaylist.ForeColor = App.CurrentTheme.TextColor
        LVPlaylist.InsertionLineColor = App.CurrentTheme.TextColor
        ListBoxPlaylistSearch.BackColor = App.CurrentTheme.BackColor
        ListBoxPlaylistSearch.ForeColor = App.CurrentTheme.TextColor
        BtnPlay.BackColor = App.CurrentTheme.ButtonBackColor
        BtnStop.BackColor = App.CurrentTheme.ButtonBackColor
        BtnReverse.BackColor = App.CurrentTheme.ButtonBackColor
        BtnForward.BackColor = App.CurrentTheme.ButtonBackColor
        BtnPrevious.BackColor = App.CurrentTheme.ButtonBackColor
        BtnNext.BackColor = App.CurrentTheme.ButtonBackColor
        BtnVolume.BackColor = App.CurrentTheme.ButtonBackColor
        BtnVolume.ForeColor = App.CurrentTheme.ButtonTextColor
        BtnVolume.MuteXColor = Color.Firebrick
        BtnVolume.TextColor = App.CurrentTheme.ButtonTextColor
        BtnVolume.BarBackColor = App.CurrentTheme.BackColor
        BtnVolume.BarFillColor = App.CurrentTheme.TextColor
        DBEXLeft.BarColor = App.CurrentTheme.TextColor
        DBEXRight.BarColor = App.CurrentTheme.TextColor
        DBEXVertLeft.BarColor = App.CurrentTheme.TextColor
        DBEXVertRight.BarColor = App.CurrentTheme.TextColor
        TrackBarPosition.ButtonColor = App.CurrentTheme.ButtonBackColor
        TrackBarPosition.HighlightedButtonColor = App.CurrentTheme.ButtonBackColor
        TrackBarPosition.PushedButtonEndColor = App.CurrentTheme.TextColor
        If TxtBoxPlaylistSearch.Text = PlaylistSearchTitle Then TxtBoxPlaylistSearch.ForeColor = App.CurrentTheme.InactiveSearchTextColor 'Set the search box inactive text color
        If PlayState = PlayStates.Playing Then
            BtnPlay.Image = App.CurrentTheme.PlayerPause
        Else
            BtnPlay.Image = App.CurrentTheme.PlayerPlay
        End If
        BtnStop.Image = App.CurrentTheme.PlayerStop
        BtnNext.Image = App.CurrentTheme.PlayerNext
        BtnPrevious.Image = App.CurrentTheme.PlayerPrevious
        BtnForward.Image = App.CurrentTheme.PlayerFastForward
        BtnReverse.Image = App.CurrentTheme.PlayerFastReverse
        CoBoxPlaylists.BackColor = App.CurrentTheme.BackColor
        CoBoxPlaylists.ForeColor = App.CurrentTheme.TextColor
        TipPlayerEX.BackColor = App.CurrentTheme.BackColor
        TipPlayerEX.ForeColor = App.CurrentTheme.TextColor
        TipPlayerEX.BorderColor = App.CurrentTheme.ButtonBackColor
        TipCMPlaylist.BackColor = App.CurrentTheme.BackColor
        TipCMPlaylist.ForeColor = App.CurrentTheme.TextColor
        TipCMPlaylist.BorderColor = App.CurrentTheme.ButtonBackColor
        TipLV.BackColor = App.CurrentTheme.BackColor
        TipLV.ForeColor = App.CurrentTheme.TextColor
        TipLV.BorderColor = App.CurrentTheme.ButtonBackColor
        ResumeLayout()
        'Debug.Print("Player Theme Set")
    End Sub
    Friend Sub SetColors() 'Used By Options Form
        SetAccentColor(True)
        SetTheme()
    End Sub
    Friend Sub ReThemeMenus()
        App.ThemeMenu(MenuPlayer)
        App.ThemeMenu(CMPlaylist)
        App.ThemeMenu(CMRatings)
        VisualizerHost.SetVisualizersMenu()
    End Sub

    ' Speech Recognition
    Friend Sub InitializeVoice()
        If App.VoiceEngine IsNot Nothing Then
            AddHandler App.VoiceEngine.CommandRecognized, AddressOf OnVoiceCommandRecognized
            AddHandler App.VoiceEngine.SearchRequested, AddressOf OnVoiceSearchRequested
            AddHandler App.VoiceEngine.PlayTargetRequested, AddressOf OnVoicePlayTargetRequested
        End If
        RefreshSpeechGrammar()
    End Sub
    Friend Sub StopVoice()
        If App.VoiceEngine IsNot Nothing Then
            RemoveHandler App.VoiceEngine.CommandRecognized, AddressOf OnVoiceCommandRecognized
            RemoveHandler App.VoiceEngine.SearchRequested, AddressOf OnVoiceSearchRequested
            RemoveHandler App.VoiceEngine.PlayTargetRequested, AddressOf OnVoicePlayTargetRequested
        End If
    End Sub
    Private Sub OnVoiceCommandRecognized(ByVal command As String)
        ' Ensure UI thread execution
        If Me.InvokeRequired Then
            Me.BeginInvoke(Sub() OnVoiceCommandRecognized(command))
            Return
        End If

        Debug.Print("Voice Command Recognized: " & command)

        Select Case command.ToLowerInvariant()
            Case "play music"
                If PlayState <> PlayStates.Playing AndAlso LVPlaylist.Items.Count > 0 Then TogglePlay()
            Case "pause music"
                If PlayState = PlayStates.Playing Then TogglePlay()
            Case "stop music"
                UserStopPlay()
                LVPlaylist.Focus()
            Case "previous song"
                If LVPlaylist.Items.Count > 0 Then
                    PlayPrevious()
                    LVPlaylist.Focus()
                End If
            Case "next song"
                If LVPlaylist.Items.Count > 0 Then
                    PlayNext()
                    LVPlaylist.Focus()
                End If
            Case "playmode once"
                App.Settings.PlayMode = App.PlayModes.None
                ShowPlayMode()
                SetTipPlayer()
            Case "playmode repeat"
                App.Settings.PlayMode = App.PlayModes.Repeat
                ShowPlayMode()
                SetTipPlayer()
            Case "playmode linear"
                App.Settings.PlayMode = App.PlayModes.Linear
                ShowPlayMode()
                SetTipPlayer()
            Case "playmode shuffle"
                App.Settings.PlayMode = App.PlayModes.Random
                ShowPlayMode()
                SetTipPlayer()
            Case "volume up"
                App.AdjustSystemVolume(10)
            Case "volume down"
                App.AdjustSystemVolume(-10)
        End Select
    End Sub
    Private Sub OnVoiceSearchRequested(ByVal searchQuery As String)
        ' Ensure thread safety if speech event fires off-thread
        If Me.InvokeRequired Then
            Me.Invoke(Sub() OnVoiceSearchRequested(searchQuery))
            Return
        End If

        Debug.Print("Voice Search Requested: " & searchQuery)

        TxtBoxPlaylistSearch.Text = searchQuery
        TxtBoxPlaylistSearchTextChanged(Nothing, New EventArgs)
        TxtBoxPlaylistSearch.Focus()
        ' select none and put cusor at end
        TxtBoxPlaylistSearch.SelectionStart = TxtBoxPlaylistSearch.Text.Length
    End Sub
    Private Sub OnVoicePlayTargetRequested(ByVal targetKey As String)
        ' Ensure UI thread execution
        If Me.InvokeRequired Then
            Me.BeginInvoke(Sub() OnVoicePlayTargetRequested(targetKey))
            Return
        End If
        If LVPlaylist Is Nothing OrElse LVPlaylist.Items.Count = 0 Then Return

        Debug.Print("Voice Play Target Requested: " & targetKey)

        ' Find the exact ListViewItem by matching its unique key (Filename)
        For Each item As ListViewItem In LVPlaylist.Items
            If item.SubItems.Count > PlaylistPathColumnIndex Then
                Dim itemKey As String = item.SubItems(PlaylistPathColumnIndex).Text

                If String.Equals(itemKey, targetKey, StringComparison.OrdinalIgnoreCase) Then
                    ' 1. Select the item in the UI
                    LVPlaylist.SelectedItems.Clear()
                    item.Selected = True
                    item.Focused = True

                    ' 2. Scroll the ListView directly to this item
                    EnsureVisibleCentered(LVPlaylist, item.Index)

                    ' 3. Trigger your playback routine for the selected item
                    PlayFromPlaylist()
                    Exit For
                End If
            End If
        Next
    End Sub
    ''' <summary>
    ''' Extracts playlist phrases mapped to unique keys and loads them into the speech engine off the UI thread.
    ''' </summary>
    Friend Async Sub RefreshSpeechGrammar()
        If Not App.Settings.EnableVoiceCommands OrElse App.VoiceEngine Is Nothing Then Return

        ' Ensure only one refresh runs at a time; drop or wait for concurrent calls
        If Not Await refreshLockVoiceGrammar.WaitAsync(0) Then Return ' Skip if already refreshing

        Try
            If LVPlaylist Is Nothing OrElse LVPlaylist.Items.Count = 0 Then
                App.VoiceEngine.ClearGrammars()
                App.VoicePhraseToKeyMap.Clear()
                Debug.Print("Voice Grammar cleared (playlist is empty).")
                Skye.Common.Log.Write("Voice Grammar Cleared, playlist is empty.")
                Return
            End If

            Dim starttime As TimeSpan = Computer.Clock.LocalTime.TimeOfDay
            Dim removeSpaces As Boolean = App.Settings.PlaylistTitleRemoveSpaces
            Dim videoTag As String = App.Settings.PlaylistVideoIdentifier
            Dim separator As String = App.Settings.PlaylistTitleSeparator

            ' 1. Snapshot UI items safely on the UI thread
            Dim itemSnapshots As New List(Of KeyValuePair(Of String, String))()
            For Each item As ListViewItem In LVPlaylist.Items
                Dim rawDisplay As String = item.Text
                Dim uniqueKey As String = ""
                If item.SubItems.Count > PlaylistPathColumnIndex Then
                    uniqueKey = item.SubItems(PlaylistPathColumnIndex).Text
                End If

                If Not String.IsNullOrWhiteSpace(rawDisplay) AndAlso Not String.IsNullOrWhiteSpace(uniqueKey) Then
                    itemSnapshots.Add(New KeyValuePair(Of String, String)(rawDisplay, uniqueKey))
                End If
            Next

            ' 2. Process phrases and build a LOCAL dictionary off the UI thread first
            Await Task.Run(Async Function()
                               App.VoiceEngine.Stop()

                               Dim localPhraseMap As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

                               Dim expandPascalCase As Func(Of String, String) = Function(input As String)
                                                                                     If String.IsNullOrWhiteSpace(input) Then Return ""
                                                                                     Dim text As String = System.Text.RegularExpressions.Regex.Replace(input, "(?<=[a-z])(?=[A-Z])", " ")
                                                                                     Return System.Text.RegularExpressions.Regex.Replace(text, "\s+", " ").Trim()
                                                                                 End Function

                               For Each entry In itemSnapshots
                                   If IsStream(entry.Value) OrElse IsAudioCD(entry.Value) Then
                                       If Not localPhraseMap.ContainsKey(entry.Key) Then
                                           localPhraseMap.Add(entry.Key, entry.Value)
                                       End If
                                   Else
                                       Dim rawDisplay As String = entry.Key
                                       Dim key As String = entry.Value

                                       If Not String.IsNullOrWhiteSpace(videoTag) Then
                                           rawDisplay = rawDisplay.Replace(videoTag, "")
                                       End If

                                       Dim rawChunks As New List(Of String)()
                                       If Not String.IsNullOrWhiteSpace(separator) AndAlso separator <> " " AndAlso rawDisplay.Contains(separator) Then
                                           rawChunks.AddRange(rawDisplay.Split(New String() {separator}, StringSplitOptions.RemoveEmptyEntries))
                                       Else
                                           rawChunks.AddRange(rawDisplay.Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries))
                                       End If

                                       For Each chunk In rawChunks
                                           Dim spokenPhrase As String = expandPascalCase(chunk)
                                           If spokenPhrase.Length > 2 AndAlso Not localPhraseMap.ContainsKey(spokenPhrase) Then
                                               localPhraseMap.Add(spokenPhrase, key)
                                           End If
                                       Next

                                       Dim fullSpokenPhrase As String = expandPascalCase(rawDisplay)
                                       If fullSpokenPhrase.Length > 2 AndAlso Not localPhraseMap.ContainsKey(fullSpokenPhrase) Then
                                           localPhraseMap.Add(fullSpokenPhrase, key)
                                       End If
                                   End If
                               Next

                               ' 3. Atomically commit local map to the global App dictionary
                               SyncLock App.VoicePhraseToKeyMap
                                   App.VoicePhraseToKeyMap.Clear()
                                   For Each kvp In localPhraseMap
                                       If Not App.VoicePhraseToKeyMap.ContainsKey(kvp.Key) Then
                                           App.VoicePhraseToKeyMap.Add(kvp.Key, kvp.Value)
                                       End If
                                   Next
                               End SyncLock

                               ' 4. Load grammars and restart engine safely
                               Await App.VoiceEngine.LoadGrammarAsync()
                               App.VoiceEngine.Start()

                               Debug.Print("Voice Grammar Refreshed with " & App.VoicePhraseToKeyMap.Count & " phrases.")
                               Skye.Common.Log.Write("Voice Grammar Refreshed with " & App.VoicePhraseToKeyMap.Count & " phrases (" + Skye.Common.GenerateLogTime(starttime, My.Computer.Clock.LocalTime.TimeOfDay, True) + ")")
                           End Function)

        Finally
            refreshLockVoiceGrammar.Release()
        End Try

    End Sub

    ' Custom Playlist ListView Truncation ToolTips (Strictly for Column 0 / Title)
    Friend Sub HookPlaylistListViewColumnTooltip(lv As ListView, tip As ToolTipEX)
        Dim lastItem As ListViewItem = Nothing

        AddHandler lv.MouseMove,
                Sub(sender, e)
                    If lv.View <> View.Details OrElse lv.Columns.Count = 0 Then
                        tip.HideTooltip()
                        Exit Sub
                    End If

                    Dim hitInfo As ListViewHitTestInfo = lv.HitTest(e.Location)

                    If hitInfo.Item IsNot Nothing Then
                        Dim colWidth As Integer = lv.Columns(0).Width
                        Dim itemRect As Rectangle = hitInfo.Item.Bounds

                        ' itemRect.Left automatically accounts for horizontal scrolling (becomes negative when scrolled right)
                        Dim colLeft As Integer = itemRect.Left
                        Dim colRight As Integer = colLeft + colWidth

                        ' Verify the mouse is strictly over Column 0
                        If e.Location.X >= colLeft AndAlso e.Location.X <= colRight Then
                            Dim subItemText As String = hitInfo.Item.SubItems(0).Text

                            If String.IsNullOrEmpty(subItemText) Then
                                tip.HideTooltip()
                                lastItem = Nothing
                                Exit Sub
                            End If

                            ' Measure text using standard ListView flags
                            Dim flags As TextFormatFlags = TextFormatFlags.SingleLine Or
                                                           TextFormatFlags.NoPrefix Or
                                                           TextFormatFlags.LeftAndRightPadding
                            Dim textSize As Size = TextRenderer.MeasureText(subItemText, lv.Font, New Size(Integer.MaxValue, Integer.MaxValue), flags)

                            Dim cellPadding As Integer = 16
                            If lv.SmallImageList IsNot Nothing OrElse lv.CheckBoxes Then
                                cellPadding += 20
                            End If

                            If textSize.Width > (colWidth - cellPadding) Then
                                ' Prevent spamming if hovering the same item
                                If hitInfo.Item IsNot lastItem Then
                                    lastItem = hitInfo.Item

                                    ' Compute screen rectangle using the scrolled position
                                    Dim subItemRect As New Rectangle(colLeft, itemRect.Top, colWidth, itemRect.Height)
                                    Dim screenRect As New Rectangle(lv.PointToScreen(subItemRect.Location), subItemRect.Size)

                                    Dim pos As New Point(screenRect.Left + 2, screenRect.Bottom + 2)

                                    ' Clamp horizontally using working area
                                    Dim wa As Rectangle = Screen.FromPoint(pos).WorkingArea
                                    Dim tipWidth As Integer = textSize.Width + tip.TextPadding * 2
                                    If pos.X + tipWidth > wa.Right Then
                                        pos.X = wa.Right - tipWidth - 5
                                    End If

                                    tip.ShowTooltipAt(pos, subItemText)
                                End If
                            Else
                                tip.HideTooltip()
                                lastItem = Nothing
                            End If
                        Else
                            tip.HideTooltip()
                            lastItem = Nothing
                        End If
                    Else
                        tip.HideTooltip()
                        lastItem = Nothing
                    End If
                End Sub

        AddHandler lv.MouseLeave,
                Sub(sender, e)
                    tip.HideTooltip()
                    lastItem = Nothing
                End Sub
    End Sub

End Class
