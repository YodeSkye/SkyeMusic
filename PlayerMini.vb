Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices

Public Class PlayerMini
    Inherits Form

    ' DECLARATIONS
    Private Enum HitZone
        None
        Body
        Previous
        PlayPause
        StopPlayback
        NextTrack
        ToggleTimeMode
    End Enum
    Private Structure OverlayLayout
        Public PillRect As RectangleF
        Public ButtonRowRect As RectangleF
        Public MarqueeRect As RectangleF
        Public SlotWidth As Single
    End Structure
    Private ReadOnly _diameterDip As Single = 150.0F
    Private _albumArt As Image
    Private _currentTitle As String = ""
    Private _isPlaying As Boolean = False
    Private _activeVisualizer As Player.IVisualizer
    Private _showingArt As Boolean = False
    Private _marqueeOffsetPx As Single = 0.0F
    Private _lastMarqueeTick As Long = Environment.TickCount64
    Private _posSec As Integer
    Private _durSec As Integer
    Private _isStream As Boolean
    Private _lastTopText As String = String.Empty
    Private _lastBottomText As String = String.Empty
    Private _hoverZone As HitZone = HitZone.None
    Private _topPillRect As RectangleF = RectangleF.Empty
    Private _dragging As Boolean = False
    Private _dragOffset As Point
    Private ImagePlay As Image
    Private ImagePause As Image
    Private ImageStop As Image
    Private ImagePrevious As Image
    Private ImageNext As Image
    Private ReadOnly _artLock As New Object()
    Private ReadOnly _renderTimer As New Timer With {.Interval = 16} ' ~60 FPS for arc/visualizer
    Private ReadOnly _topmostTimer As New Timer With {.Interval = 3000}

    ' FORM EVENTS
    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim cp = MyBase.CreateParams
            cp.ExStyle = (cp.ExStyle Or Skye.WinAPI.WS_EX_LAYERED Or Skye.WinAPI.WS_EX_TOOLWINDOW) And Not Skye.WinAPI.WS_EX_APPWINDOW
            Return cp
        End Get
    End Property
    Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
        Get
            Return True
        End Get
    End Property
    Private Sub PlayerMiniLayered_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Text = My.Application.Info.Title & " Mini Player"
        _currentTitle = App.FrmPlayer.PlaylistCurrentText

        If App.Settings.SaveWindowMetrics AndAlso App.Settings.PlayerMiniLocation.Y >= 0 Then
            Dim loc = App.Settings.PlayerMiniLocation
            CheckMove(loc)
            Location = loc
        Else
            Dim wa = Screen.PrimaryScreen.WorkingArea
            Dim d = PixelDiameter()
            Location = New Point(wa.Right - d, wa.Bottom - d)
        End If

        AddHandler App.FrmPlayer.TitleChanged, AddressOf OnTitleChanged
        AddHandler App.FrmPlayer.PositionChanged, AddressOf OnPlayerPositionChanged

        If App.FrmPlayer.MiniPlayerVisualizer Is Nothing Then
            Dim vType = App.FrmPlayer.VisualizerHost.GetTypeFromName(App.Settings.Visualizer)
            _activeVisualizer = CType(Activator.CreateInstance(vType), Player.IVisualizer)
        Else
            _activeVisualizer = App.FrmPlayer.MiniPlayerVisualizer
        End If
        AttachVisualizer(_activeVisualizer)

        AddHandler _topmostTimer.Tick, AddressOf EnforceTopMost
        AddHandler _renderTimer.Tick, AddressOf OnRenderTimerTick

        SetButtonIcons()
        SetPlayState()
        SyncLayeredBounds()
        RenderLayeredFrame()

        _topmostTimer.Start()
        _renderTimer.Start()

        KeyPreview = True
        ShowInTaskbar = False
    End Sub
    Private Sub PlayerMiniLayered_FormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        _renderTimer.Stop()
        _topmostTimer.Stop()
        RemoveHandler App.FrmPlayer.TitleChanged, AddressOf OnTitleChanged
        RemoveHandler App.FrmPlayer.PositionChanged, AddressOf OnPlayerPositionChanged
        App.FrmPlayer.MiniPlayerVisualizer = Nothing
        DisposeButtonIcons()
        SyncLock _artLock
            _albumArt?.Dispose()
            _albumArt = Nothing
        End SyncLock
    End Sub
    Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
    End Sub
    Protected Overrides Sub OnPaint(e As PaintEventArgs)
    End Sub
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Select Case keyData
            Case Keys.Left
                App.FrmPlayer.UpdatePosition(False, 10)
                Return True
            Case Keys.Right
                App.FrmPlayer.UpdatePosition(True, 10)
                Return True
        End Select
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function
    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        If e.Alt Then
            MyBase.OnKeyDown(e)
            Return
        End If

        If e.Control Then
            Select Case e.KeyCode
                Case Keys.D
                    If e.Shift Then App.ShowDevTools()
                Case Keys.Space
                    e.SuppressKeyPress = True
                    App.FrmPlayer.UserStopPlay()
                    SetPlayState()
            End Select
            MyBase.OnKeyDown(e)
            Return
        End If

        If Not e.Shift Then
            Select Case e.KeyCode
                Case Keys.Escape, Keys.P
                    e.SuppressKeyPress = True
                    App.SetMiniPlayer()
                Case Keys.Space
                    e.SuppressKeyPress = True
                    App.FrmPlayer.TogglePlay()
                    SetPlayState()
                Case Keys.OemQuestion
                    e.SuppressKeyPress = True
                    App.FrmPlayer.ShowNowPlayingToast(App.FrmPlayer.PlaylistCurrentText)
                Case Keys.M
                    e.SuppressKeyPress = True
                    App.SetSystemMute(Not App.CurrentMute)
                Case Keys.N
                    e.SuppressKeyPress = True
                    App.FrmPlayer.PlayNext()
                    SetPlayState()
                Case Keys.B
                    e.SuppressKeyPress = True
                    App.FrmPlayer.PlayPrevious()
                    SetPlayState()
                Case Keys.L
                    e.SuppressKeyPress = True
                    App.ShowLibrary()
                Case Keys.D
                    e.SuppressKeyPress = True
                    App.ShowDirectory()
                Case Keys.V
                    e.SuppressKeyPress = True
                    App.FrmPlayer.ToggleVisualizer()
            End Select
        End If

        MyBase.OnKeyDown(e)
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        If _hoverZone <> HitZone.None Then
            _hoverZone = HitZone.None
            RenderLayeredFrame()
        End If
    End Sub
    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)

        MyBase.OnMouseDown(e)
        Dim zone = HitTest(e.Location)

        If e.Button = MouseButtons.Right AndAlso zone <> HitZone.None AndAlso Not _showingArt Then
            ShowVisualizerMenu()
            Exit Sub
        End If

        If e.Button = MouseButtons.Left Then
            Select Case zone
                Case HitZone.Previous
                    App.FrmPlayer.PlayPrevious()
                    SetPlayState()
                Case HitZone.PlayPause
                    App.FrmPlayer.TogglePlay()
                    SetPlayState()
                Case HitZone.StopPlayback
                    App.FrmPlayer.UserStopPlay()
                    SetPlayState()
                Case HitZone.NextTrack
                    App.FrmPlayer.PlayNext()
                    SetPlayState()
                Case HitZone.ToggleTimeMode
                    App.Settings.PlayerPositionShowElapsed = Not App.Settings.PlayerPositionShowElapsed
                    _lastTopText = BuildTopTimeText()
                Case HitZone.Body
                    _dragging = True
                    Me.Capture = True
                    _dragOffset = New Point(Control.MousePosition.X - Me.Left, Control.MousePosition.Y - Me.Top)
            End Select
        End If
    End Sub
    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)

        If _dragging Then
            Dim nextLoc = New Point(MousePosition.X - _dragOffset.X, MousePosition.Y - _dragOffset.Y)
            CheckMove(nextLoc)
            Location = nextLoc
            App.Settings.PlayerMiniLocation = nextLoc
            RenderLayeredFrame()
            Exit Sub
        End If

        Dim zone = HitTest(e.Location)
        If zone <> _hoverZone Then
            _hoverZone = zone
            RenderLayeredFrame()
        End If

    End Sub
    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        _dragging = False
        Me.Capture = False
    End Sub

    ' HANDLERS
    Private Sub OnRenderTimerTick(sender As Object, e As EventArgs)
        Dim hoverChanged = SyncHoverFromScreenCursor()
        If Not _dragging OrElse hoverChanged Then
            RenderLayeredFrame()
        End If
    End Sub
    Private Sub OnTitleChanged(newTitle As String)
        If IsDisposed Then Exit Sub
        _currentTitle = newTitle
        _marqueeOffsetPx = 0.0F
        RenderLayeredFrame()
    End Sub
    Private Sub OnPlayerPositionChanged(posSec As Integer, durSec As Integer, isStream As Boolean)
        If Me.IsDisposed OrElse Not Me.IsHandleCreated Then Return
        If Me.InvokeRequired Then
            Me.BeginInvoke(Sub() OnPlayerPositionChanged(posSec, durSec, isStream))
            Return
        End If

        _posSec = Math.Max(0, posSec)
        _durSec = Math.Max(0, durSec)
        _isStream = isStream

        Dim topText = BuildTopTimeText()
        Dim bottomText = BuildBottomDurationText()

        If String.Equals(topText, _lastTopText, StringComparison.Ordinal) AndAlso
       String.Equals(bottomText, _lastBottomText, StringComparison.Ordinal) Then
            Return
        End If

        _lastTopText = topText
        _lastBottomText = bottomText
    End Sub
    Private Sub EnforceTopMost(sender As Object, e As EventArgs)
        If IsDisposed OrElse Not IsHandleCreated Then Exit Sub
        Skye.WinAPI.SetWindowPos(
            Me.Handle,
            Skye.WinAPI.HWND_TOPMOST,
            0, 0, 0, 0,
            Skye.WinAPI.SWP_NOMOVE Or Skye.WinAPI.SWP_NOSIZE Or Skye.WinAPI.SWP_NOACTIVATE)
    End Sub

    ' DRAWING METHODS
    Private Sub RenderLayeredFrame()
        If IsDisposed OrElse Not IsHandleCreated Then Exit Sub

        Dim sizePx = Math.Max(16, PixelDiameter())
        Dim strokePx = Math.Max(2.0F, 4.0F * GetDpiScale())
        Dim inset = Math.Min(strokePx, sizePx * 0.25F)
        Dim outerRect As New RectangleF(inset, inset, sizePx - inset * 2.0F, sizePx - inset * 2.0F)
        Dim borderPx = Math.Max(1.0F, 2.5F * GetDpiScale())

        Using artSnapshot As Image = CloneAlbumArtSnapshot()
            Using surface As New Bitmap(sizePx, sizePx, PixelFormat.Format32bppArgb)
                Using g = Graphics.FromImage(surface)
                    g.Clear(Color.Transparent)
                    g.SmoothingMode = SmoothingMode.AntiAlias
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic
                    g.PixelOffsetMode = PixelOffsetMode.Half
                    g.CompositingMode = CompositingMode.SourceOver

                    ' 0. Solid circular theme backing disc
                    Using baseBrush As New SolidBrush(App.CurrentTheme.BackColor)
                        g.FillEllipse(baseBrush, outerRect)
                    End Using

                    ' 1. Circular interior: visualizer if active, otherwise album art
                    Dim drewVisualizer = False
                    If App.FrmPlayer IsNot Nothing AndAlso (App.FrmPlayer.Visualizer AndAlso _activeVisualizer IsNot Nothing) OrElse _albumArt Is Nothing Then
                        Dim vizState = g.Save()
                        Try
                            Using clipPath As New GraphicsPath()
                                clipPath.AddEllipse(outerRect)
                                g.SetClip(clipPath, CombineMode.Replace)
                                drewVisualizer = TryDrawVisualizerLayer(g, outerRect)
                            End Using
                        Catch ex As Exception
                            Debug.WriteLine($"Viz layer error: {ex.Message}")
                            drewVisualizer = False
                        Finally
                            g.Restore(vizState)
                        End Try
                        _showingArt = False
                    End If

                    If Not drewVisualizer AndAlso artSnapshot IsNot Nothing Then
                        Try
                            Dim artRect As New RectangleF(
                                outerRect.X + borderPx * 0.5F,
                                outerRect.Y + borderPx * 0.5F,
                                outerRect.Width - borderPx,
                                outerRect.Height - borderPx)
                            DrawCircularImage(g, artSnapshot, artRect)
                        Catch
                            ' Backing disc remains visible
                        End Try
                        _showingArt = True
                    End If

                    ' 2. Subtle circular outer border
                    DrawOuterBevelFrame(g, sizePx, GetDpiScale())

                    ' 3. Overlay pill with playback controls and title marquee and time pills
                    Dim scale = GetDpiScale()
                    DrawOverlayPill(g, sizePx, scale)
                    DrawTimePills(g, sizePx, scale)

                End Using

                PushBitmapToLayeredWindow(surface, Me.Location)
            End Using
        End Using
    End Sub
    Private Sub DrawOverlayPill(g As Graphics, sizePx As Integer, scale As Single)
        If _hoverZone = HitZone.None AndAlso Not _dragging Then Exit Sub

        Dim layout = GetOverlayLayout(sizePx, scale)
        Dim pillRect = layout.PillRect
        Dim radius = Math.Min(Math.Min(pillRect.Width, pillRect.Height) * 0.45F, 18.0F * scale)

        Using path = CreateRoundedRectPath(pillRect, radius)
            Using pillBrush As New SolidBrush(Color.FromArgb(215, App.CurrentTheme.BackColor))
                g.FillPath(pillBrush, path)
            End Using

            Dim baseCol = App.CurrentTheme.BackColor
            Dim luminance = (0.299F * baseCol.R + 0.587F * baseCol.G + 0.114F * baseCol.B) / 255.0F
            Dim edgeCol = If(luminance < 0.5F,
                             ControlPaint.Light(baseCol, 0.45F),
                             ControlPaint.Dark(baseCol, 0.45F))

            Using borderPen As New Pen(Color.FromArgb(220, edgeCol), Math.Max(1.5F, 1.5F * scale))
                borderPen.Alignment = Drawing2D.PenAlignment.Inset
                g.DrawPath(borderPen, path)
            End Using
        End Using

        Dim zones = {HitZone.Previous, HitZone.PlayPause, HitZone.StopPlayback, HitZone.NextTrack}
        Dim playPauseIcon = If(_isPlaying, ImagePause, ImagePlay)
        Dim icons = {ImagePrevious, playPauseIcon, ImageStop, ImageNext}

        For i = 0 To 3
            Dim slotRect As New RectangleF(
                layout.ButtonRowRect.X + i * layout.SlotWidth,
                layout.ButtonRowRect.Y,
                layout.SlotWidth,
                layout.ButtonRowRect.Height)

            If _hoverZone = zones(i) Then
                Dim hoverRect = RectangleF.Inflate(slotRect, -3.0F * scale, -2.0F * scale)
                Using hoverPath = CreateRoundedRectPath(hoverRect, hoverRect.Height * 0.45F)
                    Using hoverBrush As New SolidBrush(Color.FromArgb(95, App.CurrentTheme.BackColor))
                        g.FillPath(hoverBrush, hoverPath)
                    End Using
                End Using
            End If

            Dim icon = icons(i)
            If icon IsNot Nothing Then
                Dim drawSize = Math.Min(CSng(icon.Width), Math.Min(slotRect.Width, slotRect.Height) * 0.64F)
                Dim dst As New RectangleF(
                    slotRect.X + (slotRect.Width - drawSize) * 0.5F,
                    slotRect.Y + (slotRect.Height - drawSize) * 0.5F,
                    drawSize,
                    drawSize)
                g.DrawImage(icon, dst)
            End If
        Next

        Dim title = If(_currentTitle, "").Trim()
        If title.Length > 0 Then
            DrawClippedMarquee(g, title, layout.MarqueeRect, scale)
        End If
    End Sub
    Private Sub DrawClippedMarquee(g As Graphics, title As String, bounds As RectangleF, scale As Single)
        Dim w = Math.Max(1, CInt(Math.Floor(bounds.Width)))
        Dim h = Math.Max(1, CInt(Math.Floor(bounds.Height)))
        If w <= 4 OrElse h <= 4 Then Exit Sub

        Dim flags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine

        Using font As New Font(App.CurrentTheme.BaseFont.FontFamily, Math.Max(12.0F, 12.0F * scale), FontStyle.Bold)
            Dim textSize = TextRenderer.MeasureText(title, font, New Size(Integer.MaxValue, Integer.MaxValue), flags)
            Dim now = Environment.TickCount64
            Dim dtSec = Math.Min(0.1F, Math.Max(0.0F, (now - _lastMarqueeTick) / 1000.0F))
            If Not _dragging Then _lastMarqueeTick = now

            Using strip As New Bitmap(w, h, PixelFormat.Format32bppArgb)
                Using sg = Graphics.FromImage(strip)
                    sg.Clear(Color.Transparent)
                    sg.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit
                    sg.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias

                    Dim fg = App.CurrentTheme.TextColor
                    Dim yOffset = CInt(Math.Round(-4.0F * scale))

                    Using brush As New SolidBrush(fg)
                        If textSize.Width <= w Then
                            _marqueeOffsetPx = 0.0F
                            Using sf As New StringFormat(StringFormatFlags.NoWrap)
                                sf.Alignment = StringAlignment.Center
                                sf.LineAlignment = StringAlignment.Center
                                sg.DrawString(title, font, brush, New RectangleF(0, yOffset, w, h), sf)
                            End Using
                        Else
                            Dim speedPx = 22.0F * scale
                            Dim gapPx = 24.0F * scale
                            Dim cycleW = Math.Max(1.0F, textSize.Width + gapPx)
                            If Not _dragging Then
                                _marqueeOffsetPx = (_marqueeOffsetPx + speedPx * dtSec) Mod cycleW
                            End If

                            Dim y = (h - textSize.Height) \ 2 + yOffset
                            Dim x1 = -_marqueeOffsetPx
                            sg.DrawString(title, font, brush, x1, y)

                            Dim x2 = x1 + cycleW
                            If x2 < w Then
                                sg.DrawString(title, font, brush, x2, y)
                            End If
                        End If
                    End Using
                End Using

                Dim prevInterp = g.InterpolationMode
                Dim prevComp = g.CompositingQuality
                Try
                    g.InterpolationMode = Drawing2D.InterpolationMode.NearestNeighbor
                    g.CompositingQuality = Drawing2D.CompositingQuality.HighQuality
                    g.DrawImage(strip, bounds.X, bounds.Y, w, h)
                Finally
                    g.InterpolationMode = prevInterp
                    g.CompositingQuality = prevComp
                End Try
            End Using
        End Using
    End Sub
    Private Sub DrawTimePills(g As Graphics, sizePx As Integer, scale As Single)
        _topPillRect = RectangleF.Empty

        If _hoverZone = HitZone.None AndAlso Not _dragging Then Exit Sub

        Dim maxW = sizePx * 0.56F
        Dim topY = sizePx * 0.23F
        Dim bottomY = sizePx * 0.77F

        If Not String.IsNullOrEmpty(_lastTopText) Then
            _topPillRect = DrawTimePill(g, _lastTopText, topY, maxW, scale, isTopPill:=True)
        End If

        If Not String.IsNullOrEmpty(_lastBottomText) Then
            DrawTimePill(g, _lastBottomText, bottomY, maxW, scale, isTopPill:=False)
        End If
    End Sub
    Private Function DrawTimePill(g As Graphics, text As String, centerY As Single, maxWidth As Single, scale As Single, isTopPill As Boolean) As RectangleF
        If String.IsNullOrWhiteSpace(text) Then Return RectangleF.Empty

        Dim pillH = Math.Max(16.0F, 18.0F * scale)
        Using font As New Font(App.CurrentTheme.BaseFont.FontFamily, Math.Max(10, 10.0F * scale), FontStyle.Regular)
            Dim measured = TextRenderer.MeasureText(text, font, New Size(Integer.MaxValue, Integer.MaxValue), TextFormatFlags.NoPadding)
            Dim padX = 8.0F * scale
            Dim pillW = Math.Min(maxWidth, Math.Max(36.0F * scale, measured.Width + padX * 2.0F))
            Dim sizePx = PixelDiameter()
            Dim rect As New RectangleF((sizePx - pillW) * 0.5F, centerY - pillH * 0.5F, pillW, pillH)
            Dim radius = pillH * 0.5F

            Using path = CreateRoundedRectPath(rect, radius)
                Dim fillAlpha = If(isTopPill AndAlso _hoverZone = HitZone.ToggleTimeMode, 235, 205)
                Using fillBrush As New SolidBrush(Color.FromArgb(fillAlpha, App.CurrentTheme.BackColor))
                    g.FillPath(fillBrush, path)
                End Using

                Dim baseCol = App.CurrentTheme.BackColor
                Dim luminance = (0.299F * baseCol.R + 0.587F * baseCol.G + 0.114F * baseCol.B) / 255.0F
                Dim edgeCol = If(luminance < 0.5F,
                             ControlPaint.Light(baseCol, 0.45F),
                             ControlPaint.Dark(baseCol, 0.45F))

                Using borderPen As New Pen(Color.FromArgb(210, edgeCol), Math.Max(1.25F, 1.25F * scale))
                    borderPen.Alignment = PenAlignment.Inset
                    g.DrawPath(borderPen, path)
                End Using
            End Using
            ' Render glyph text onto an isolated ARGB scratch bitmap like DrawClippedMarquee
            Dim textW = Math.Max(1, CInt(Math.Ceiling(rect.Width - 4.0F * scale)))
            Dim textH = Math.Max(1, CInt(Math.Ceiling(rect.Height)))

            Using textBmp As New Bitmap(textW, textH, PixelFormat.Format32bppArgb)
                Using tg = Graphics.FromImage(textBmp)
                    tg.Clear(Color.Transparent)
                    tg.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit
                    tg.SmoothingMode = SmoothingMode.AntiAlias

                    Dim yNudge = 1.0F * scale ' try 1.5F..3.0F if your font has tall ascenders
                    Using brush As New SolidBrush(App.CurrentTheme.TextColor)
                        Using sf As New StringFormat(StringFormatFlags.NoWrap)
                            sf.Alignment = StringAlignment.Center
                            sf.LineAlignment = StringAlignment.Center
                            tg.DrawString(text, font, brush, New RectangleF(0, yNudge, textW, textH), sf)
                        End Using
                    End Using
                End Using

                Dim prevInterp = g.InterpolationMode
                Dim prevComp = g.CompositingQuality
                Try
                    g.InterpolationMode = InterpolationMode.NearestNeighbor
                    g.CompositingQuality = CompositingQuality.HighQuality
                    g.DrawImage(textBmp, rect.X + (rect.Width - textW) * 0.5F, rect.Y, textW, textH)
                Finally
                    g.InterpolationMode = prevInterp
                    g.CompositingQuality = prevComp
                End Try
            End Using
            Return rect
        End Using
    End Function
    Private Sub DrawOuterBevelFrame(g As Graphics, sizePx As Integer, scale As Single)
        Dim prevSmooth = g.SmoothingMode
        g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias

        Try
            Dim rimWidth = Math.Max(4.0F, 7.0F * scale)
            Dim inset = Math.Max(1.0F, 1.5F * scale)
            Dim outerRect As New RectangleF(inset, inset, sizePx - inset * 2.0F, sizePx - inset * 2.0F)

            ' 1. Outer dark lip / drop-edge for depth
            'Using outerPen As New Pen(Color.FromArgb(145, 0, 0, 0), Math.Max(1.5F, 2.0F * scale))
            '    g.DrawEllipse(outerPen, outerRect)
            'End Using

            ' 2. Directional metallic/theme bevel ring (top-left light -> bottom-right shadow)
            Dim bevelRect = RectangleF.Inflate(outerRect, -rimWidth * 0.45F, -rimWidth * 0.45F)
            Dim baseCol = App.CurrentTheme.BackColor
            Dim hiCol = ControlPaint.Light(baseCol, 0.45F)
            Dim loCol = ControlPaint.Dark(baseCol, 0.55F)

            Using gradBrush As New Drawing2D.LinearGradientBrush(
                New PointF(outerRect.Left, outerRect.Top),
                New PointF(outerRect.Right, outerRect.Bottom),
                Color.FromArgb(225, hiCol),
                Color.FromArgb(235, loCol))

                Using bevelPen As New Pen(gradBrush, rimWidth)
                    g.DrawEllipse(bevelPen, bevelRect)
                End Using
            End Using

            ' 3. Crisp top-left specular highlight arc (glass/metal catchlight)
            'Dim specRect = RectangleF.Inflate(outerRect, -1.5F * scale, -1.5F * scale)
            'Using specPen As New Pen(Color.FromArgb(150, Color.White), Math.Max(1.0F, 1.0F * scale))
            '    g.DrawArc(specPen, specRect, 195.0F, 130.0F)
            'End Using

        Finally
            g.SmoothingMode = prevSmooth
        End Try
    End Sub
    Private Sub PushBitmapToLayeredWindow(argbBitmap As Bitmap, screenPos As Point)
        If argbBitmap Is Nothing OrElse argbBitmap.Width <= 0 OrElse argbBitmap.Height <= 0 Then Exit Sub

        Dim screenDc = Skye.WinAPI.GetDC(IntPtr.Zero)
        Dim memDc = Skye.WinAPI.CreateCompatibleDC(screenDc)
        Dim hBitmap = IntPtr.Zero
        Dim oldBitmap = IntPtr.Zero

        Try
            Dim w = argbBitmap.Width
            Dim h = argbBitmap.Height

            Dim bmi As New Skye.WinAPI.DibBitmapInfoHeader()
            bmi.biSize = System.Runtime.InteropServices.Marshal.SizeOf(bmi)
            bmi.biWidth = w
            bmi.biHeight = -h
            bmi.biPlanes = 1
            bmi.biBitCount = 32
            bmi.biCompression = 0

            Dim bitsPtr As IntPtr = IntPtr.Zero
            hBitmap = Skye.WinAPI.CreateDIBSection(memDc, bmi, 0UI, bitsPtr, IntPtr.Zero, 0UI)
            If hBitmap = IntPtr.Zero OrElse bitsPtr = IntPtr.Zero Then Exit Try

            oldBitmap = Skye.WinAPI.SelectObject(memDc, hBitmap)

            Dim rect As New Rectangle(0, 0, w, h)
            Dim data = argbBitmap.LockBits(rect, Imaging.ImageLockMode.ReadOnly, Imaging.PixelFormat.Format32bppArgb)
            Try
                Dim rowBytes(w * 4 - 1) As Byte

                For y = 0 To h - 1
                    Dim srcRow = IntPtr.Add(data.Scan0, y * data.Stride)
                    System.Runtime.InteropServices.Marshal.Copy(srcRow, rowBytes, 0, rowBytes.Length)

                    For x = 0 To w - 1
                        Dim idx = x * 4
                        Dim a = CInt(rowBytes(idx + 3))
                        If a = 0 Then
                            rowBytes(idx) = 0
                            rowBytes(idx + 1) = 0
                            rowBytes(idx + 2) = 0
                        ElseIf a < 255 Then
                            rowBytes(idx) = CByte((CInt(rowBytes(idx)) * a + 127) \ 255)
                            rowBytes(idx + 1) = CByte((CInt(rowBytes(idx + 1)) * a + 127) \ 255)
                            rowBytes(idx + 2) = CByte((CInt(rowBytes(idx + 2)) * a + 127) \ 255)
                        End If
                    Next

                    Dim dstRow = IntPtr.Add(bitsPtr, y * w * 4)
                    System.Runtime.InteropServices.Marshal.Copy(rowBytes, 0, dstRow, rowBytes.Length)
                Next
            Finally
                argbBitmap.UnlockBits(data)
            End Try

            Dim pptDst As New Skye.WinAPI.POINT With {.X = screenPos.X, .Y = screenPos.Y}
            Dim pptSrc As New Skye.WinAPI.POINT With {.X = 0, .Y = 0}
            Dim psize As New Skye.WinAPI.SIZE With {.cx = w, .cy = h}
            Dim blend = New Skye.WinAPI.BLENDFUNCTION With {
            .BlendOp = Skye.WinAPI.AC_SRC_OVER,
            .BlendFlags = 0,
            .SourceConstantAlpha = 255,
            .AlphaFormat = Skye.WinAPI.AC_SRC_ALPHA
        }

            Dim ok = Skye.WinAPI.UpdateLayeredWindow(Me.Handle, screenDc, pptDst, psize, memDc, pptSrc, 0, blend, Skye.WinAPI.ULW_ALPHA)
            If Not ok Then
                Debug.WriteLine($"ULW failed: err={System.Runtime.InteropServices.Marshal.GetLastWin32Error()}, handle={Me.Handle}, size={w}x{h}, pos={screenPos}")
            End If
        Finally
            If oldBitmap <> IntPtr.Zero Then Skye.WinAPI.SelectObject(memDc, oldBitmap)
            If hBitmap <> IntPtr.Zero Then Skye.WinAPI.DeleteObject(hBitmap)
            If memDc <> IntPtr.Zero Then Skye.WinAPI.DeleteDC(memDc)
            Skye.WinAPI.ReleaseDC(IntPtr.Zero, screenDc)
        End Try
    End Sub

    ' VISUALIZER METHODS
    Friend Sub AttachVisualizer(v As Player.IVisualizer)
        If App.FrmPlayer.MiniPlayerVisualizer IsNot Nothing AndAlso
           App.FrmPlayer.MiniPlayerVisualizer IsNot v Then
            App.FrmPlayer.MiniPlayerVisualizer.Stop()
        End If

        _activeVisualizer = v
        EnsureVisualizerHandle(_activeVisualizer?.DockedControl)
        App.FrmPlayer.MiniPlayerVisualizer = v

        _activeVisualizer?.Start()

        RenderLayeredFrame()
    End Sub
    Private Function EnsureVisualizerHandle(ctrl As Control) As Boolean
        If ctrl Is Nothing OrElse ctrl.IsDisposed Then Return False
        If Not ctrl.IsHandleCreated Then
            Try
                ctrl.CreateControl()
            Catch
                Return False
            End Try
        End If
        Return ctrl.IsHandleCreated AndAlso ctrl.Width > 0 AndAlso ctrl.Height > 0
    End Function
    Private Function TryDrawVisualizerLayer(g As Graphics, target As RectangleF) As Boolean
        Dim ctrl = _activeVisualizer?.DockedControl
        If Not EnsureVisualizerHandle(ctrl) Then Return False

        Try
            Dim w = Math.Max(1, ctrl.Width)
            Dim h = Math.Max(1, ctrl.Height)

            Using snap As New Bitmap(w, h, PixelFormat.Format32bppArgb)
                ctrl.DrawToBitmap(snap, New Rectangle(0, 0, w, h))
                If Not BitmapHasVisiblePixels(snap) Then Return False

                Dim trim = If(Math.Min(w, h) > 12, 2, 0)
                Dim sideSrc = Math.Max(1, Math.Min(w, h) - trim * 2)
                Dim srcRect As New RectangleF(trim, trim, sideSrc, sideSrc)

                Dim safeScale = GetVisualizerSafeScale()
                Dim sideDst = Math.Max(1, CInt(Math.Round(Math.Min(target.Width, target.Height) * safeScale)))

                Using vizBmp As New Bitmap(sideDst, sideDst, PixelFormat.Format32bppArgb)
                    Using vg = Graphics.FromImage(vizBmp)
                        vg.Clear(Color.Transparent)
                        vg.SmoothingMode = SmoothingMode.AntiAlias
                        vg.InterpolationMode = InterpolationMode.HighQualityBicubic
                        vg.PixelOffsetMode = PixelOffsetMode.Half
                        vg.CompositingMode = CompositingMode.SourceOver

                        Using attrs As New ImageAttributes()
                            attrs.SetWrapMode(WrapMode.Clamp)
                            vg.DrawImage(
                                snap,
                                New Rectangle(0, 0, sideDst, sideDst),
                                srcRect.X,
                                srcRect.Y,
                                srcRect.Width,
                                srcRect.Height,
                                GraphicsUnit.Pixel,
                                attrs)
                        End Using
                    End Using

                    ' Fade the outer 2px of the snapshot so 1.0F corners cannot sawtooth the rim
                    ApplyFeatherAlphaMask(vizBmp, sideDst * 0.5F - 2.0F, sideDst * 0.5F)

                    Dim dstX = target.X + (target.Width - sideDst) * 0.5F
                    Dim dstY = target.Y + (target.Height - sideDst) * 0.5F

                    Dim state = g.Save()
                    Try
                        g.SmoothingMode = SmoothingMode.AntiAlias
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic
                        g.PixelOffsetMode = PixelOffsetMode.Half
                        g.CompositingMode = CompositingMode.SourceOver
                        g.DrawImage(vizBmp, dstX, dstY, sideDst, sideDst)
                    Finally
                        g.Restore(state)
                    End Try
                End Using

                Return True
            End Using
        Catch ex As Exception
            Debug.WriteLine($"VizSnap error: {ex.Message}")
            Return False
        End Try
    End Function
    Private Function BitmapHasVisiblePixels(bmp As Bitmap) As Boolean
        Dim rect As New Rectangle(0, 0, bmp.Width, bmp.Height)
        Dim data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Try
            Dim stride = Math.Abs(data.Stride)
            Dim buffer(stride * bmp.Height - 1) As Byte
            Marshal.Copy(data.Scan0, buffer, 0, buffer.Length)

            For i = 0 To buffer.Length - 4 Step 4
                Dim b = buffer(i)
                Dim gr = buffer(i + 1)
                Dim r = buffer(i + 2)
                Dim a = buffer(i + 3)
                If a > 8 AndAlso (r > 12 OrElse gr > 12 OrElse b > 12) Then
                    Return True
                End If
            Next
            Return False
        Finally
            bmp.UnlockBits(data)
        End Try
    End Function
    Private Sub ShowVisualizerMenu()
        Dim menu As New ContextMenuStrip With {
            .Font = App.CurrentTheme.SubBaseFont}
        App.ThemeMenu(menu)

        ' Loop through available visualizers
        For Each vizName In App.FrmPlayer.VisualizerHost.GetVisualizerNames()
            Dim item As New ToolStripMenuItem(vizName) With {
            .Font = menu.Font
        }

            ' Check the active one
            If vizName.Equals(App.Settings.Visualizer, StringComparison.OrdinalIgnoreCase) Then
                item.Checked = True
            End If

            AddHandler item.Click,
            Sub()
                ' Update global selection
                App.Settings.Visualizer = vizName

                ' Reload main player visualizer
                App.FrmPlayer.ShowMedia()

                ' Reload mini visualizer
                Dim vType = App.FrmPlayer.VisualizerHost.GetTypeFromName(vizName)
                Dim miniV = CType(Activator.CreateInstance(vType), Player.IVisualizer)
                AttachVisualizer(miniV)
                miniV.Start()
            End Sub

            menu.Items.Add(item)
        Next

        menu.Show(Cursor.Position)
    End Sub

    ' INTEROP
    Friend Sub SetPlayState()
        _isPlaying = (App.FrmPlayer.PlayState = App.PlayStates.Playing)
        RenderLayeredFrame()
    End Sub
    Friend Sub SetAlbumArt(img As Image)
        Dim nextClone As Image = Nothing

        If img IsNot Nothing Then
            Try
                nextClone = New Bitmap(img)
            Catch
                nextClone = Nothing
            End Try
        End If

        Dim oldArt As Image = Nothing
        SyncLock _artLock
            oldArt = _albumArt
            _albumArt = nextClone
        End SyncLock

        oldArt?.Dispose()
        RenderLayeredFrame()
    End Sub
    Private Function GetPlaybackProgress() As Single
        ' Wire to your player duration/position safely (avoid divide-by-zero)
        Return 0.0F
    End Function
    Friend Sub SetColors()
        SetButtonIcons()
        RenderLayeredFrame()
    End Sub

    ' HELPER METHODS
    Private Sub SyncLayeredBounds()
        Dim d = PixelDiameter()
        AutoScaleMode = AutoScaleMode.None
        FormBorderStyle = FormBorderStyle.None
        If Me.Size.Width <> d OrElse Me.Size.Height <> d Then
            Me.Size = New Size(d, d)
        End If
    End Sub
    Private Function GetVisualizerSafeScale() As Single
        Dim hinted = TryCast(_activeVisualizer, Player.ICircularVisualizerHint)
        If hinted Is Nothing Then Return 1.0F

        Dim scale = hinted.MiniPlayerSafeScale
        If Single.IsNaN(scale) OrElse Single.IsInfinity(scale) Then Return 1.0F

        Return Math.Max(0.55F, Math.Min(1.0F, scale))
    End Function
    Private Function GetDpiScale() As Single
        Return Me.DeviceDpi / 96.0F
    End Function
    Private Function PixelDiameter() As Integer
        Return Math.Max(64, CInt(Math.Round(_diameterDip * GetDpiScale())))
    End Function
    Private Function CloneAlbumArtSnapshot() As Image
        SyncLock _artLock
            If _albumArt Is Nothing Then Return Nothing
            Try
                Return New Bitmap(_albumArt)
            Catch
                Return Nothing
            End Try
        End SyncLock
    End Function
    Private Sub DrawCircularImage(g As Graphics, img As Image, dest As RectangleF)
        Dim w = Math.Max(1, CInt(Math.Ceiling(dest.Width)))
        Dim h = Math.Max(1, CInt(Math.Ceiling(dest.Height)))

        ' 1. Resize cleanly with DrawImage (same path your old player uses)
        Using scaled As New Bitmap(w, h, PixelFormat.Format32bppPArgb)
            Using gs As Graphics = Graphics.FromImage(scaled)
                gs.InterpolationMode = InterpolationMode.HighQualityBicubic
                gs.CompositingQuality = CompositingQuality.HighQuality
                gs.SmoothingMode = SmoothingMode.HighQuality
                gs.PixelOffsetMode = PixelOffsetMode.HighQuality

                ' Cover-crop math so aspect ratio stays intact
                Dim scale = Math.Max(CSng(w) / img.Width, CSng(h) / img.Height)
                Dim srcW = img.Width * scale
                Dim srcH = img.Height * scale
                Dim ox = (w - srcW) * 0.5F
                Dim oy = (h - srcH) * 0.5F

                gs.DrawImage(img, New RectangleF(ox, oy, srcW, srcH))
            End Using

            ' 2. Fill the anti-aliased circle at 1:1 (no brush scaling!)
            Dim oldSmooth = g.SmoothingMode
            Dim oldComp = g.CompositingQuality
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.CompositingQuality = CompositingQuality.HighQuality

            Using tb As New TextureBrush(scaled, WrapMode.Clamp)
                tb.TranslateTransform(dest.X, dest.Y)
                g.FillEllipse(tb, dest)
            End Using

            g.SmoothingMode = oldSmooth
            g.CompositingQuality = oldComp
        End Using
    End Sub
    Private Sub ApplyFeatherAlphaMask(bmp As Bitmap, innerRadiusPx As Single, outerRadiusPx As Single)
        If bmp Is Nothing Then Exit Sub

        Dim cx = bmp.Width * 0.5F
        Dim cy = bmp.Height * 0.5F
        Dim span = Math.Max(0.5F, outerRadiusPx - innerRadiusPx)

        Dim rect As New Rectangle(0, 0, bmp.Width, bmp.Height)
        Dim data = bmp.LockBits(rect, Imaging.ImageLockMode.ReadWrite, Imaging.PixelFormat.Format32bppArgb)

        Try
            Dim stride = Math.Abs(data.Stride)
            Dim buf(stride * bmp.Height - 1) As Byte
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, buf, 0, buf.Length)

            For y = 0 To bmp.Height - 1
                Dim dy = (y + 0.5F) - cy
                Dim rowOffset = y * stride

                For x = 0 To bmp.Width - 1
                    Dim dx = (x + 0.5F) - cx
                    Dim dist = CSng(Math.Sqrt(dx * dx + dy * dy))

                    If dist >= outerRadiusPx Then
                        Dim idx = rowOffset + x * 4
                        buf(idx) = 0
                        buf(idx + 1) = 0
                        buf(idx + 2) = 0
                        buf(idx + 3) = 0
                    ElseIf dist > innerRadiusPx Then
                        Dim t = 1.0F - ((dist - innerRadiusPx) / span)
                        Dim idx = rowOffset + x * 4
                        Dim a = CInt(buf(idx + 3))
                        Dim newA = CInt(Math.Round(a * t))
                        If newA <= 0 Then
                            buf(idx) = 0
                            buf(idx + 1) = 0
                            buf(idx + 2) = 0
                            buf(idx + 3) = 0
                        Else
                            buf(idx + 3) = CByte(Math.Min(255, newA))
                        End If
                    End If
                Next
            Next

            System.Runtime.InteropServices.Marshal.Copy(buf, 0, data.Scan0, buf.Length)
        Finally
            bmp.UnlockBits(data)
        End Try
    End Sub
    Private Function CreateRoundedRectPath(r As RectangleF, radius As Single) As GraphicsPath
        Dim path As New GraphicsPath()
        Dim d = radius * 2.0F
        path.AddArc(r.X, r.Y, d, d, 180, 90)
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90)
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
        path.CloseFigure()
        Return path
    End Function
    Private Function SyncHoverFromScreenCursor() As Boolean
        If _dragging OrElse IsDisposed OrElse Not IsHandleCreated Then Return False
        Dim clientPt = Me.PointToClient(Control.MousePosition)
        Dim zone = HitTest(clientPt)
        If zone <> _hoverZone Then
            _hoverZone = zone
            Return True
        End If
        Return False
    End Function
    Private Function HitTest(pt As Point) As HitZone
        Dim sizePx = PixelDiameter()
        Dim scale = GetDpiScale()

        Dim r = sizePx * 0.5F
        Dim dx = pt.X - r
        Dim dy = pt.Y - r
        If (dx * dx + dy * dy) > (r * r) Then Return HitZone.None

        Dim overlayVisible = (_hoverZone <> HitZone.None OrElse _dragging)
        If overlayVisible AndAlso Not _topPillRect.IsEmpty AndAlso _topPillRect.Contains(pt.X, pt.Y) Then
            Return HitZone.ToggleTimeMode
        End If

        Dim layout = GetOverlayLayout(sizePx, scale)
        If layout.ButtonRowRect.Contains(pt.X, pt.Y) Then
            Dim slot = Math.Max(0, Math.Min(3, CInt(Math.Floor((pt.X - layout.ButtonRowRect.X) / layout.SlotWidth))))
            Select Case slot
                Case 0 : Return HitZone.Previous
                Case 1 : Return HitZone.PlayPause
                Case 2 : Return HitZone.StopPlayback
                Case 3 : Return HitZone.NextTrack
            End Select
        End If

        Return HitZone.Body
    End Function
    Private Function GetOverlayLayout(sizePx As Integer, scale As Single) As OverlayLayout
        Dim pillW = sizePx * 0.76F
        Dim pillH = 44.0F * scale
        Dim pillX = (sizePx - pillW) * 0.5F
        Dim pillY = (sizePx - pillH) * 0.5F
        Dim pillRect As New RectangleF(pillX, pillY, pillW, pillH)

        Dim btnRowH = pillH * 0.55F
        Dim buttonRowRect As New RectangleF(pillX, pillY, pillW, btnRowH)
        Dim marqueeRect As New RectangleF(
            pillX + 8.0F * scale,
            pillY + btnRowH,
            pillW - 16.0F * scale,
            pillH - btnRowH)

        Return New OverlayLayout With {
            .PillRect = pillRect,
            .ButtonRowRect = buttonRowRect,
            .MarqueeRect = marqueeRect,
            .SlotWidth = pillW / 4.0F
        }
    End Function
    Private Function BuildTopTimeText() As String
        If App.Settings.PlayerPositionShowElapsed Then
            Return FormatSeconds(_posSec)
        End If

        If _isStream AndAlso _durSec <= 0 Then
            Return "00:00"
        End If

        Dim remSec = Math.Max(0, _durSec - _posSec)
        Return "-" & FormatSeconds(remSec)
    End Function
    Private Function BuildBottomDurationText() As String
        If _durSec <= 0 Then Return String.Empty
        Return FormatSeconds(_durSec)
    End Function
    Private Function FormatSeconds(totalSec As Integer) As String
        Dim clamped = Math.Max(0, totalSec)
        Dim ts = TimeSpan.FromSeconds(clamped)
        If ts.TotalHours >= 1 Then
            Return $"{CInt(Math.Floor(ts.TotalHours))}:{ts.Minutes:D2}:{ts.Seconds:D2}"
        End If
        Return $"{ts.Minutes:D2}:{ts.Seconds:D2}"
    End Function
    Private Sub SetButtonIcons()
        DisposeButtonIcons()
        Dim tint = App.CurrentTheme.ButtonTextColor
        Dim iconPx = Math.Max(16, CInt(Math.Round(16.0F * GetDpiScale())))

        ImagePlay = App.ResizeImage(App.TintIcon(My.Resources.ImageMiniPlayerPlay, tint), iconPx)
        ImagePause = App.ResizeImage(App.TintIcon(My.Resources.ImageMiniPlayerPause, tint), iconPx)
        ImageStop = App.ResizeImage(App.TintIcon(My.Resources.ImageMiniPlayerStop, tint), iconPx)
        ImagePrevious = App.ResizeImage(App.TintIcon(My.Resources.ImageMiniPlayerPrevious, tint), iconPx)
        ImageNext = App.ResizeImage(App.TintIcon(My.Resources.ImageMiniPlayerNext, tint), iconPx)
    End Sub
    Private Sub DisposeButtonIcons()
        For Each img In {ImagePlay, ImagePause, ImageStop, ImagePrevious, ImageNext}
            img?.Dispose()
        Next
        ImagePlay = Nothing
        ImagePause = Nothing
        ImageStop = Nothing
        ImagePrevious = Nothing
        ImageNext = Nothing
    End Sub
    Private Sub CheckMove(ByRef location As Point)
        Dim wa = System.Windows.Forms.Screen.FromPoint(location).WorkingArea
        Dim d = Math.Max(16, PixelDiameter())
        Dim snapPx = Math.Max(4, CInt(Math.Round(8.0F * GetDpiScale())))
        Dim nudgePx = CInt(Math.Round(1.0F * GetDpiScale())) ' or 0 if you don't actually want bleed
        Dim maxX = wa.Right - d
        Dim maxY = wa.Bottom - d
        Dim x = location.X
        Dim y = location.Y

        ' Snap to left/right working-area edges when within threshold
        If Math.Abs(x - wa.Left) <= snapPx Then
            x = wa.Left
        ElseIf Math.Abs(maxX - x) <= snapPx Then
            x = maxX
        End If

        ' Snap to top/bottom working-area edges when within threshold
        If Math.Abs(y - wa.Top) <= snapPx Then
            y = wa.Top
        ElseIf Math.Abs(maxY - y) <= snapPx Then
            y = maxY
        End If

        ' Final clamp so multi-monitor transitions stay inside bounds
        location.X = Math.Max(wa.Left, Math.Min(x, maxX))
        location.Y = Math.Max(wa.Top, Math.Min(y, maxY))

        ' Nudge to edge
        If location.X = wa.Left Then location.X -= nudgePx
        If location.X = wa.Right - d Then location.X += nudgePx
        If location.Y = wa.Top Then location.Y -= nudgePx
        If location.Y = wa.Bottom - d Then location.Y += nudgePx

    End Sub
    Private Function GetCircleEdgeInsetPx() As Integer
        Dim sizePx = Math.Max(16, PixelDiameter())
        Dim strokePx = Math.Max(2.0F, 4.0F * GetDpiScale())
        Return CInt(Math.Round(Math.Min(strokePx, sizePx * 0.25F)))
    End Function

End Class