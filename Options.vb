Imports System.Data.SQLite
Imports System.IO
Imports SkyeMusic.My
Imports TagLib.Riff

Public Class Options

    ' Declarations
    Private UIFolderBrowser As New FolderBrowserDialog
    Private uiFileBrowser As New OpenFileDialog
    Private _playlistsDirty As Boolean

    ' Form Events
    Protected Overrides Sub WndProc(ByRef m As System.Windows.Forms.Message)
        Try
            Select Case m.Msg
                Case Skye.WinAPI.WM_DWMCOLORIZATIONCOLORCHANGED
                    SetAccentColor()
                    ApplyAccentForCurrentVisualizerSettingsPanel()
            End Select
        Catch ex As Exception
            Skye.Common.Log.Write("Options WndProc Handler Error" + Chr(13) + ex.ToString)
        Finally
            MyBase.WndProc(m)
        End Try
    End Sub
    Private Sub Options_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        Text = "Options For " + Application.Info.Title
        SetAccentColor()
        SetTheme()
        ReThemeMenus()

        'Settings
        Select Case App.Settings.AudioOutputModule
            Case App.AudioOutputModuleTypes.DirectSound : ChkBoxVolumeBoost.Checked = True
            Case App.AudioOutputModuleTypes.WASAPI : ChkBoxVolumeBoost.Checked = False
        End Select
        Select Case App.Settings.PlayerPositionShowElapsed
            Case True : RadBtnElapsed.Checked = True
            Case False : RadBtnRemaining.Checked = True
        End Select
        CoBoxPlayMode.Items.Clear()
        CoBoxPlayMode.Items.Add("Play Once")
        CoBoxPlayMode.Items.Add("Repeat")
        CoBoxPlayMode.Items.Add("Play Next")
        CoBoxPlayMode.Items.Add("Shuffle")
        CoBoxPlayMode.SelectedIndex = App.Settings.PlayMode
        CoBoxVisualizers.Items.Clear()
        For Each vis In App.FrmPlayer.VisualizerHost.GetVisualizerNames
            CoBoxVisualizers.Items.Add(vis)
        Next
        CoBoxVisualizers.SelectedItem = App.Settings.Visualizer
        CoBoxPlaylistDefaultAction.Items.Clear()
        CoBoxPlaylistDefaultAction.Items.Add(PlaylistActions.Play.ToString)
        CoBoxPlaylistDefaultAction.Items.Add(PlaylistActions.Queue.ToString)
        CoBoxPlaylistDefaultAction.SelectedIndex = App.Settings.PlaylistDefaultAction
        CoBoxPlaylistSearchAction.Items.Clear()
        CoBoxPlaylistSearchAction.Items.Add(PlaylistActions.Play.ToString)
        CoBoxPlaylistSearchAction.Items.Add(PlaylistActions.Queue.ToString)
        CoBoxPlaylistSearchAction.Items.Add("Select Only")
        CoBoxPlaylistSearchAction.SelectedIndex = Settings.PlaylistSearchAction
        CoBoxTheme.Items.Clear()
        CoBoxTheme.Items.Add("Blue Accent")
        CoBoxTheme.Items.Add("Pink Accent")
        CoBoxTheme.Items.Add("Emerald Accent")
        CoBoxTheme.Items.Add("Violet Accent")
        CoBoxTheme.Items.Add("Amber Accent")
        CoBoxTheme.Items.Add("Teal Accent")
        CoBoxTheme.Items.Add("High Contrast")
        CoBoxTheme.Items.Add(Themes.Light.ToString)
        CoBoxTheme.Items.Add(Themes.Dark.ToString)
        CoBoxTheme.Items.Add("Dark Pink")
        CoBoxTheme.Items.Add(Themes.Blossom.ToString)
        CoBoxTheme.Items.Add("Crimson Ember")
        CoBoxTheme.Items.Add("Midnight Blue")
        CoBoxTheme.Items.Add("Forest Green")
        CoBoxTheme.Items.Add("Solar Gold")
        CoBoxTheme.Items.Add(Themes.Amethyst.ToString)
        CoBoxTheme.Items.Add(Themes.Glacier.ToString)
        CoBoxTheme.SelectedIndex = Settings.Theme
        CoBoxPlaylistTitleFormat.Items.Clear()
        CoBoxPlaylistTitleFormat.Items.Add("Use FileName As Title")
        CoBoxPlaylistTitleFormat.Items.Add("Song")
        CoBoxPlaylistTitleFormat.Items.Add("Song Genre")
        CoBoxPlaylistTitleFormat.Items.Add("Song, Artist")
        CoBoxPlaylistTitleFormat.Items.Add("Song, Artist, Album")
        CoBoxPlaylistTitleFormat.Items.Add("Song, Album, Artist")
        CoBoxPlaylistTitleFormat.Items.Add("Song, Artist, Genre")
        CoBoxPlaylistTitleFormat.Items.Add("Song, Genre, Artist")
        CoBoxPlaylistTitleFormat.Items.Add("Song, Artist, Album, Genre")
        CoBoxPlaylistTitleFormat.Items.Add("Song, Album, Artist, Genre")
        CoBoxPlaylistTitleFormat.Items.Add("Song, Genre, Artist, Album")
        CoBoxPlaylistTitleFormat.Items.Add("Artist, Song")
        CoBoxPlaylistTitleFormat.Items.Add("Artist, Song, Album")
        CoBoxPlaylistTitleFormat.Items.Add("Artist, Album, Song")
        CoBoxPlaylistTitleFormat.Items.Add("Artist, Genre, Song")
        CoBoxPlaylistTitleFormat.Items.Add("Artist, Song, Genre")
        CoBoxPlaylistTitleFormat.Items.Add("Artist, Song, Album, Genre")
        CoBoxPlaylistTitleFormat.Items.Add("Artist, Genre, Song, Album")
        CoBoxPlaylistTitleFormat.Items.Add("Album, Song, Artist")
        CoBoxPlaylistTitleFormat.Items.Add("Album, Artist, Song")
        CoBoxPlaylistTitleFormat.Items.Add("Album, Genre, Song, Artist")
        CoBoxPlaylistTitleFormat.Items.Add("Album, Genre, Artist, Song")
        CoBoxPlaylistTitleFormat.Items.Add("Album, Song, Artist, Genre")
        CoBoxPlaylistTitleFormat.Items.Add("Album, Artist, Song, Genre")
        CoBoxPlaylistTitleFormat.Items.Add("Genre, Song")
        CoBoxPlaylistTitleFormat.Items.Add("Genre, Song, Artist")
        CoBoxPlaylistTitleFormat.Items.Add("Genre, Artist, Song")
        CoBoxPlaylistTitleFormat.Items.Add("Genre, Album, Song, Artist")
        CoBoxPlaylistTitleFormat.Items.Add("Genre, Album, Artist, Song")
        CoBoxPlaylistTitleFormat.Items.Add("Genre, Song, Artist, Album")
        CoBoxPlaylistTitleFormat.Items.Add("Genre, Song, Album, Artist")
        CoBoxPlaylistTitleFormat.SelectedIndex = Settings.PlaylistTitleFormat
        CkBoxPlaylistRemoveSpaces.Checked = Settings.PlaylistTitleRemoveSpaces
        TxtBoxPlaylistTitleSeparator.Text = Settings.PlaylistTitleSeparator
        TxtBoxPlaylistVideoIdentifier.Text = Settings.PlaylistVideoIdentifier
        TxtBoxStatusMessageDisplayTime.Text = Settings.PlaylistStatusMessageDisplayTime.ToString
        ShowPlaylists()
        LBLibrarySearchFolders.Items.Clear()
        For Each item In Settings.LibrarySearchFolders
            LBLibrarySearchFolders.Items.Add(item)
        Next
        CkBoxShowNowPlayingToast.Checked = Settings.ShowNowPlayingToast
        Select Case Settings.NowPlayingToastLocation
            Case Skye.UI.ToastLocation.TopLeft : RadBtnNPTTopLeft.Checked = True
            Case Skye.UI.ToastLocation.TopCenter : RadBtnNPTTopCenter.Checked = True
            Case Skye.UI.ToastLocation.TopRight : RadBtnNPTTopRight.Checked = True
            Case Skye.UI.ToastLocation.MiddleLeft : RadBtnNPTMiddleLeft.Checked = True
            Case Skye.UI.ToastLocation.MiddleCenter : RadBtnNPTMiddleCenter.Checked = True
            Case Skye.UI.ToastLocation.MiddleRight : RadBtnNPTMiddleRight.Checked = True
            Case Skye.UI.ToastLocation.BottomLeft : RadBtnNPTBottomLeft.Checked = True
            Case Skye.UI.ToastLocation.BottomCenter : RadBtnNPTBottomCenter.Checked = True
            Case Skye.UI.ToastLocation.BottomRight : RadBtnNPTBottomRight.Checked = True
        End Select
        If App.Settings.ShowNowPlayingToast Then
            GrBoxShowNowPlayingToast.Enabled = True
        Else
            GrBoxShowNowPlayingToast.Enabled = False
        End If
        CkBoxPlayerShowMeterHoro.Checked = Settings.PlayerMetersShowHorizontal
        CkBoxPlayerShowMeterVert.Checked = Settings.PlayerMetersShowVertical
        CkBoxScrobbleEnabled.Checked = Settings.ScrobbleEnabled
        CkBoxScrobbleLBEnabled.Checked = Settings.ScrobbleListenBrainzEnabled
        CkBoxScrobbleLBNowPlaying.Checked = Settings.ScrobbleListenBrainzNowPlaying
        TxtBoxScrobbleLBToken.Text = Settings.ScrobbleListenBrainzToken
        CkBoxLibrarySearchSubFolders.Checked = Settings.LibrarySearchSubFolders
        CkBoxWatchFolders.Checked = Settings.WatcherEnabled
        CkBoxWatchFoldersUpdateLibrary.Checked = Settings.WatcherUpdateLibrary
        CkBoxWatchFoldersUpdatePlaylist.Checked = Settings.WatcherUpdatePlaylist
        CkBoxSaveWindowMetrics.Checked = Settings.SaveWindowMetrics
        CkBoxSuspendOnSessionChange.Checked = Settings.SuspendOnSessionChange
        CkBoxShowTrayIcon.Checked = Settings.ShowTrayIcon
        CkBoxMinimizeToTray.Checked = Settings.MinimizeToTray
        TxtBoxHelperApp1Name.Text = Settings.HelperApp1Name
        TxtBoxHelperApp1Path.Text = Settings.HelperApp1Path
        If System.IO.File.Exists(Settings.HelperApp1Path) Then
            TxtBoxHelperApp1Path.ForeColor = CurrentTheme.TextColor
        Else
            TxtBoxHelperApp1Path.ForeColor = Color.Red
        End If
        TxtBoxHelperApp2Name.Text = Settings.HelperApp2Name
        TxtBoxHelperApp2Path.Text = Settings.HelperApp2Path
        If System.IO.File.Exists(Settings.HelperApp2Path) Then
            TxtBoxHelperApp2Path.ForeColor = CurrentTheme.TextColor
        Else
            TxtBoxHelperApp2Path.ForeColor = Color.Red
        End If
        TxtBoxRandomHistoryUpdateInterval.Text = Settings.RandomHistoryUpdateInterval.ToString
        TxtBoxHistoryUpdateInterval.Text = Settings.HistoryUpdateInterval.ToString
        TxtBoxHistoryAutoSaveInterval.Text = Settings.HistoryAutoSaveInterval.ToString
        CkBoxEnableCompanionServer.Checked = Settings.EnableCompanionServer
        TxtBoxCompanionServerPort.Text = Settings.CompanionServerPort.ToString
        If Not Settings.EnableCompanionServer Then
            LblCompanionServerPort.Enabled = False
            TxtBoxCompanionServerPort.Enabled = False
        End If
        ChkBoxEnableAudioServer.Checked = Settings.EnableAudioStreaming
        CoBoxAudioServerBitrate.DataSource = [Enum].GetValues(GetType(App.AudioStreamBitrate))
        CoBoxAudioServerBitrate.SelectedItem = Settings.AudioStreamingBitrate
        TxtBoxAudioServerPort.Text = Settings.AudioStreamingPort.ToString
        If Not Settings.EnableAudioStreaming Then
            LblAudioServerBitrate.Enabled = False
            CoBoxAudioServerBitrate.Enabled = False
            LblAudioServerPort.Enabled = False
            TxtBoxAudioServerPort.Enabled = False
        End If
        ChkBoxEnableVoiceCommands.Checked = App.Settings.EnableVoiceCommands
        ChkBoxEnableVoicePushToTalk.Checked = App.Settings.VoicePushToTalk
        TxtBoxVoicePushToTalk.Text = Settings.HotKeyVoicePushToTalk.KeyText
        SetVoiceSettingsState()
        SetScrobbleState()
        SetPrunePlaylistButtonText()
        SetPruneHistoryButtonText()
        UpdateCompanionServerTooltip()

        App.EnableFormDragging(Me)
    End Sub
    Private Sub Options_FormClosing(sender As Object, e As FormClosingEventArgs) Handles MyBase.FormClosing
        If _playlistsDirty Then
            FrmPlayer?.SetPlaylistSelectorFromSettings()
        End If
        App.Settings.Save()
        App.FrmPlayer.ShowPlayMode()
        App.DisableFormDragging(Me)
    End Sub
    Private Sub Options_Move(sender As Object, e As EventArgs) Handles MyBase.Move
        If Visible AndAlso WindowState = FormWindowState.Normal Then
            CheckMove(Location)
        End If
    End Sub
    Private Sub Options_KeyDown(sender As Object, e As KeyEventArgs) Handles MyBase.KeyDown
        If e.KeyData = Keys.OemQuestion Then
            e.SuppressKeyPress = True
            App.FrmPlayer.ShowNowPlayingToast(App.FrmPlayer.PlaylistCurrentText)
        ElseIf e.KeyData = Keys.Escape Then
            Close()
        End If
    End Sub

    ' Control Events
    Private Sub TCOptions_SelectedIndexChanged(sender As Object, e As EventArgs) Handles TCOptions.SelectedIndexChanged
        'Debug.Print(TCOptions.SelectedTab.Name)
        Select Case TCOptions.SelectedTab.Name
            Case "TPApp"
                CoBoxTheme.Focus()
            Case "TPPlayer"
                GrBoxTime.Focus()
            Case "TPVisualizers"
                CoBoxVisualizers.Focus()
                SetVisualizerSettingsPage()
            Case "TPPlaylist"
                CoBoxPlaylistTitleFormat.Focus()
            Case "TPLibrary"
                LBLibrarySearchFolders.Focus()
        End Select
    End Sub
    Private Sub BtnOK_Click(sender As Object, e As EventArgs) Handles BtnOK.Click
        Close()
    End Sub
    Private Sub BtnPrunePlaylist_Click(sender As Object, e As EventArgs) Handles BtnPrunePlaylist.Click
        App.FrmPlayer.PrunePlaylist()
        SetPrunePlaylistButtonText()
    End Sub
    Private Sub BtnHistoryPrune_Click(sender As Object, e As EventArgs) Handles BtnHistoryPrune.Click
        App.PruneHistory()
        SetPruneHistoryButtonText()
    End Sub
    Private Sub BtnHistorySaveNow_Click(sender As Object, e As EventArgs) Handles BtnHistorySaveNow.Click
        App.SaveHistory()
    End Sub
    Private Sub BtnHistoryDBMaintenance_Click(sender As Object, e As EventArgs) Handles BtnHistoryDBMaintenance.Click
        Cursor = Cursors.WaitCursor
        Try
            Using conn As New SQLiteConnection(App.HistoryDBConnectionString)
                conn.Open()
                Using cmd = conn.CreateCommand()

                    ' Checkpoint WAL
                    cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);"
                    cmd.ExecuteNonQuery()

                    ' Integrity Check
                    cmd.CommandText = "PRAGMA integrity_check;"
                    Dim integrityResult As String = Convert.ToString(cmd.ExecuteScalar())
                    If integrityResult <> "ok" Then
                        Throw New Exception($"Integrity check failed: {integrityResult}")
                    End If

                    ' Rebuild and defragment database
                    cmd.CommandText = "VACUUM;"
                    cmd.ExecuteNonQuery()

                    ' Update query optimizer stats
                    cmd.CommandText = "ANALYZE;"
                    cmd.ExecuteNonQuery()

                    ' Optimize database for performance
                    cmd.CommandText = "PRAGMA optimize;"
                    cmd.ExecuteNonQuery()

                End Using
            End Using
            App.ShowToast("", "Play History Database Maintenance Completed Successfully")
            Skye.Common.Log.Write($"Play History Database Maintenance Completed Successfully")
        Catch ex As Exception
            App.ShowToast("Error", $"Play History Database Maintenance Failed. See Log For Details.")
            Skye.Common.Log.Write($"PLAY HISTORY DATABASE MAINTENANCE ERROR: {ex.Message}")
        Finally
            Cursor = Cursors.Default
        End Try
    End Sub
    Private Sub BtnLibrarySearchFoldersAdd_Click(sender As Object, e As EventArgs) Handles BtnLibrarySearchFoldersAdd.Click
        LibrarySearchFoldersAdd()
    End Sub
    Private Sub BtnHelperApp1_Click(sender As Object, e As EventArgs) Handles BtnHelperApp1.Click
        If String.IsNullOrEmpty(Settings.HelperApp1Path) Then
            uiFileBrowser.InitialDirectory = String.Empty
            uiFileBrowser.FileName = String.Empty
        Else
            Dim fInfo As New IO.FileInfo(Settings.HelperApp1Path)
            uiFileBrowser.InitialDirectory = fInfo.DirectoryName
            uiFileBrowser.FileName = fInfo.Name
        End If
        Dim r As DialogResult = uiFileBrowser.ShowDialog(Me)
        If r = System.Windows.Forms.DialogResult.OK And Not String.IsNullOrEmpty(uiFileBrowser.FileName) Then
            TxtBoxHelperApp1Path.Text = uiFileBrowser.FileName
            TxtBoxHelperApp1Path.Focus()
            Validate()
        End If
    End Sub
    Private Sub BtnHelperApp2_Click(sender As Object, e As EventArgs) Handles BtnHelperApp2.Click
        If String.IsNullOrEmpty(App.Settings.HelperApp2Path) Then
            uiFileBrowser.InitialDirectory = String.Empty
            uiFileBrowser.FileName = String.Empty
        Else
            Dim fInfo As New IO.FileInfo(App.Settings.HelperApp2Path)
            uiFileBrowser.InitialDirectory = fInfo.DirectoryName
            uiFileBrowser.FileName = fInfo.Name
        End If
        Dim r As DialogResult = uiFileBrowser.ShowDialog(Me)
        If r = System.Windows.Forms.DialogResult.OK And Not String.IsNullOrEmpty(uiFileBrowser.FileName) Then
            TxtBoxHelperApp2Path.Text = uiFileBrowser.FileName
            TxtBoxHelperApp2Path.Focus()
            Validate()
        End If
    End Sub
    Private Sub RadBtnElapsedClick(sender As Object, e As EventArgs) Handles RadBtnElapsed.Click
        App.Settings.PlayerPositionShowElapsed = True
        App.FrmPlayer.SetTipPlayer()
    End Sub
    Private Sub RadBtnRemainingClick(sender As Object, e As EventArgs) Handles RadBtnRemaining.Click
        App.Settings.PlayerPositionShowElapsed = False
        App.FrmPlayer.SetTipPlayer()
    End Sub
    Private Sub RadBtnNPT_Click(sender As Object, e As EventArgs) Handles RadBtnNPTTopLeft.Click, RadBtnNPTMiddleLeft.Click, RadBtnNPTBottomLeft.Click, RadBtnNPTBottomCenter.Click, RadBtnNPTMiddleCenter.Click, RadBtnNPTTopCenter.Click, RadBtnNPTTopRight.Click, RadBtnNPTMiddleRight.Click, RadBtnNPTBottomRight.Click
        Dim radbtn As RadioButton = CType(sender, RadioButton)
        Select Case radbtn.Name
            Case "RadBtnNPTTopLeft" : App.Settings.NowPlayingToastLocation = Skye.UI.ToastLocation.TopLeft
            Case "RadBtnNPTTopCenter" : App.Settings.NowPlayingToastLocation = Skye.UI.ToastLocation.TopCenter
            Case "RadBtnNPTTopRight" : App.Settings.NowPlayingToastLocation = Skye.UI.ToastLocation.TopRight
            Case "RadBtnNPTMiddleLeft" : App.Settings.NowPlayingToastLocation = Skye.UI.ToastLocation.MiddleLeft
            Case "RadBtnNPTMiddleCenter" : App.Settings.NowPlayingToastLocation = Skye.UI.ToastLocation.MiddleCenter
            Case "RadBtnNPTMiddleRight" : App.Settings.NowPlayingToastLocation = Skye.UI.ToastLocation.MiddleRight
            Case "RadBtnNPTBottomLeft" : App.Settings.NowPlayingToastLocation = Skye.UI.ToastLocation.BottomLeft
            Case "RadBtnNPTBottomCenter" : App.Settings.NowPlayingToastLocation = Skye.UI.ToastLocation.BottomCenter
            Case "RadBtnNPTBottomRight" : App.Settings.NowPlayingToastLocation = Skye.UI.ToastLocation.BottomRight
        End Select
    End Sub
    Private Sub CoBoxPlayMode_SelectionChangeCommitted(sender As Object, e As EventArgs) Handles CoBoxPlayMode.SelectionChangeCommitted
        App.Settings.PlayMode = CType(CoBoxPlayMode.SelectedIndex, App.PlayModes)
        If App.Settings.PlayMode = PlayModes.Random Then App.FrmPlayer.RandomHistoryClear()
        App.FrmPlayer.SetTipPlayer()
    End Sub
    Private Sub CoBoxVisualizers_SelectedIndexChanged(sender As Object, e As EventArgs) Handles CoBoxVisualizers.SelectedIndexChanged
        App.Settings.Visualizer = CoBoxVisualizers.SelectedItem.ToString
        App.FrmPlayer.ShowMedia()
        SetVisualizerSettingsPage()
    End Sub
    Private Sub CoBoxPlaylistDefaultAction_SelectionChangeCommitted(sender As Object, e As EventArgs) Handles CoBoxPlaylistDefaultAction.SelectionChangeCommitted
        App.Settings.PlaylistDefaultAction = CType(CoBoxPlaylistDefaultAction.SelectedIndex, App.PlaylistActions)
    End Sub
    Private Sub CoBoxPlaylistSearchAction_SelectionChangeCommitted(sender As Object, e As EventArgs) Handles CoBoxPlaylistSearchAction.SelectionChangeCommitted
        App.Settings.PlaylistSearchAction = CType(CoBoxPlaylistSearchAction.SelectedIndex, App.PlaylistActions)
    End Sub
    Private Sub CoBoxTheme_SelectionChangeCommitted(sender As Object, e As EventArgs) Handles CoBoxTheme.SelectionChangeCommitted
        App.Settings.Theme = CType(CoBoxTheme.SelectedIndex, App.Themes)
        Debug.Print("Theme set to " + App.Settings.Theme.ToString)
        App.CurrentTheme = App.GetCurrentThemeProperties
        If App.CurrentTheme.IsAccent Then SetAccentColor()
        SetTheme()
        ReThemeMenus()
        App.InvokeThemeChanged()
        App.FrmCompanionClients?.SetColors()
        App.FrmCompanionClients?.ReThemeMenus()
        App.FrmLog?.SetColors()
        App.FrmLog?.ReThemeMenus()
        App.FrmHistory?.SetColors()
        App.FrmHistory?.ReThemeMenus()
        App.FrmDirectory?.SetColors()
        App.FrmDirectory?.ReThemeMenus()
        App.FrmLibrary.SetColors()
        App.FrmLibrary.ReThemeMenus()
        App.ReThemeTrayMenu()
        App.FrmMiniPlayer?.SetColors()
        App.FrmPlayer.ReThemeMenus()
        App.FrmPlayer.SetColors()
    End Sub
    Private Sub CoBoxPlaylistTitleFormat_SelectionChangeCommitted(sender As Object, e As EventArgs) Handles CoBoxPlaylistTitleFormat.SelectionChangeCommitted
        App.Settings.PlaylistTitleFormat = CType(CoBoxPlaylistTitleFormat.SelectedIndex, App.PlaylistTitleFormats)
    End Sub
    Private Sub CoBoxAudioServerBitrate_SelectionChangeCommitted(sender As Object, e As EventArgs) Handles CoBoxAudioServerBitrate.SelectionChangeCommitted
        App.Settings.AudioStreamingBitrate = CType(CoBoxAudioServerBitrate.SelectedItem, App.AudioStreamBitrate)
        App.StopAudioStreaming()
        App.StartAudioStreaming()
    End Sub
    Private Sub TxtBox_KeyDown(sender As Object, e As KeyEventArgs) Handles TxtBoxHelperApp1Path.KeyDown, TxtBoxHelperApp1Name.KeyDown, TxtBoxHelperApp2Name.KeyDown, TxtBoxHelperApp2Path.KeyDown, TxtBoxPlaylistTitleSeparator.KeyDown, TxtBoxPlaylistVideoIdentifier.KeyDown, TxtBoxHistoryAutoSaveInterval.KeyDown, TxtBoxHistoryUpdateInterval.KeyDown, TxtBoxRandomHistoryUpdateInterval.KeyDown, TxtBoxStatusMessageDisplayTime.KeyDown, TxtBoxCompanionServerPort.KeyDown, TxtBoxAudioServerPort.KeyDown, TxtBoxScrobbleLBToken.KeyDown
        If e.KeyCode = Keys.Enter Then
            e.SuppressKeyPress = True
            Validate()
        End If
    End Sub
    Private Sub TxtBoxNumbersOnly_KeyPress(ByVal sender As Object, ByVal e As KeyPressEventArgs) Handles TxtBoxHistoryAutoSaveInterval.KeyPress, TxtBoxHistoryUpdateInterval.KeyPress, TxtBoxRandomHistoryUpdateInterval.KeyPress, TxtBoxStatusMessageDisplayTime.KeyPress
        If Not Char.IsNumber(e.KeyChar) AndAlso Not e.KeyChar = ControlChars.Back Then e.Handled = True
    End Sub
    Private Sub TxtBox_PreviewKeyDown(sender As Object, e As PreviewKeyDownEventArgs) Handles TxtBoxPlaylistTitleSeparator.PreviewKeyDown, TxtBoxPlaylistVideoIdentifier.PreviewKeyDown, MyBase.PreviewKeyDown, TxtBoxHelperApp1Path.PreviewKeyDown, TxtBoxHelperApp1Name.PreviewKeyDown, TxtBoxHelperApp2Name.PreviewKeyDown, TxtBoxHelperApp2Path.PreviewKeyDown, TxtBoxHistoryAutoSaveInterval.PreviewKeyDown, TxtBoxHistoryUpdateInterval.PreviewKeyDown, TxtBoxRandomHistoryUpdateInterval.PreviewKeyDown, TxtBoxStatusMessageDisplayTime.PreviewKeyDown, TxtBoxCompanionServerPort.PreviewKeyDown, TxtBoxScrobbleLBToken.PreviewKeyDown
        CMTxtBox.ShortcutKeys(CType(sender, TextBox), e)
    End Sub
    Private Sub TxtBoxVoicePushToTalk_KeyDown(sender As Object, e As KeyEventArgs) Handles TxtBoxVoicePushToTalk.KeyDown
        e.SuppressKeyPress = True
        e.Handled = True

        ' Ignore if only a modifier key is pressed
        If e.KeyCode = Keys.ControlKey OrElse e.KeyCode = Keys.ShiftKey OrElse e.KeyCode = Keys.Menu Then
            Exit Sub
        End If

        ' 1. Extract base key (ignoring modifiers)
        Dim baseKey As Keys = e.KeyCode

        ' 2. Calculate Win32 modifier flags byte
        Dim modByte As Byte = 0
        If e.Control Then modByte = CByte(modByte Or &H2) ' MOD_CONTROL
        If e.Shift Then modByte = CByte(modByte Or &H4)   ' MOD_SHIFT
        If e.Alt Then modByte = CByte(modByte Or &H1)     ' MOD_ALT

        Dim combinedKey As Keys = baseKey
        If (modByte And 2) = 2 Then combinedKey = combinedKey Or Keys.Control
        If (modByte And 4) = 4 Then combinedKey = combinedKey Or Keys.Shift
        If (modByte And 1) = 1 Then combinedKey = combinedKey Or Keys.Alt

        ' 3. Update your HotKey structure fields
        With Settings.HotKeyVoicePushToTalk
            .Key = combinedKey
            .KeyCode = CByte(baseKey)
            .KeyMod = modByte
        End With

        ' Update the textbox display using your structure's KeyText property or custom builder
        TxtBoxVoicePushToTalk.Text = Settings.HotKeyVoicePushToTalk.KeyText

        ' Unregister and re-register the hotkey with Windows here using the new values!
        App.UnRegisterHotKeys()
        App.GenerateHotKeyList()
        App.RegisterHotKeys()
        App.Settings.Save()

    End Sub
    Private Sub TxtBoxPlaylistTitleSeparatorValidated(sender As Object, e As EventArgs) Handles TxtBoxPlaylistTitleSeparator.Validated
        App.Settings.PlaylistTitleSeparator = TxtBoxPlaylistTitleSeparator.Text
        TxtBoxPlaylistTitleSeparator.SelectAll()
    End Sub
    Private Sub TxtBoxPlaylistVideoIdentifierValidated(sender As Object, e As EventArgs) Handles TxtBoxPlaylistVideoIdentifier.Validated
        Settings.PlaylistVideoIdentifier = TxtBoxPlaylistVideoIdentifier.Text
        TxtBoxPlaylistVideoIdentifier.SelectAll()
    End Sub
    Private Sub TxtBoxStatusMessageDisplayTime_Validated(sender As Object, e As EventArgs) Handles TxtBoxStatusMessageDisplayTime.Validated
        If Not String.IsNullOrEmpty(TxtBoxStatusMessageDisplayTime.Text) Then
            Dim interval As Byte
            Try
                interval = CByte(Val(TxtBoxStatusMessageDisplayTime.Text))
                If interval > 60 Then
                    interval = 60
                End If
            Catch
                interval = 8
            End Try
            TxtBoxStatusMessageDisplayTime.Text = interval.ToString
            TxtBoxStatusMessageDisplayTime.SelectAll()
            'Debug.Print("TxtBoxStatusMessageDisplayTime_Validated")
            App.Settings.PlaylistStatusMessageDisplayTime = interval
        End If
    End Sub
    Private Sub TxtBoxHelperApp1NameValidated(sender As Object, e As EventArgs) Handles TxtBoxHelperApp1Name.Validated
        If Not Settings.HelperApp1Name = TxtBoxHelperApp1Name.Text Then
            Settings.HelperApp1Name = TxtBoxHelperApp1Name.Text
            TxtBoxHelperApp1Name.SelectAll()
            'Debug.Print("TxtBoxHelperApp1NameValidated")
        End If
    End Sub
    Private Sub TxtBoxHelperApp1PathValidated(sender As Object, e As EventArgs) Handles TxtBoxHelperApp1Path.Validated
        TipOptions.HideTooltip()
        TipError.HideTooltip()
        If App.Settings.HelperApp1Path = TxtBoxHelperApp1Path.Text Then
            TxtBoxHelperApp1Path.ForeColor = App.CurrentTheme.TextColor
        Else
            If String.IsNullOrEmpty(TxtBoxHelperApp1Path.Text) OrElse My.Computer.FileSystem.FileExists(TxtBoxHelperApp1Path.Text) Then
                App.Settings.HelperApp1Path = TxtBoxHelperApp1Path.Text
                TxtBoxHelperApp1Path.ForeColor = App.CurrentTheme.TextColor
                TxtBoxHelperApp1Path.SelectAll()
                'Debug.Print("TxtBoxHelperApp1PathValidated")
            Else
                TxtBoxHelperApp1Path.ForeColor = Color.Red
                TipError.ShowTooltipAt(TxtBoxHelperApp1Path.PointToScreen(New Point(0, TxtBoxHelperApp1Path.Height)), "Invalid Path", SystemIcons.Error.ToBitmap)
            End If
        End If
    End Sub
    Private Sub TxtBoxHelperApp2NameValidated(sender As Object, e As EventArgs) Handles TxtBoxHelperApp2Name.Validated
        If Not Settings.HelperApp2Name = TxtBoxHelperApp2Name.Text Then
            Settings.HelperApp2Name = TxtBoxHelperApp2Name.Text
            TxtBoxHelperApp2Name.SelectAll()
            'Debug.Print("TxtBoxHelperApp2NameValidated")
        End If
    End Sub
    Private Sub TxtBoxHelperApp2PathValidated(sender As Object, e As EventArgs) Handles TxtBoxHelperApp2Path.Validated
        TipOptions.HideTooltip()
        TipError.HideTooltip()
        If App.Settings.HelperApp2Path = TxtBoxHelperApp2Path.Text Then
            TxtBoxHelperApp2Path.ForeColor = App.CurrentTheme.TextColor
        Else
            If String.IsNullOrEmpty(TxtBoxHelperApp2Path.Text) OrElse My.Computer.FileSystem.FileExists(TxtBoxHelperApp2Path.Text) Then
                App.Settings.HelperApp2Path = TxtBoxHelperApp2Path.Text
                TxtBoxHelperApp2Path.ForeColor = App.CurrentTheme.TextColor
                TxtBoxHelperApp2Path.SelectAll()
                'Debug.Print("TxtBoxHelperApp2PathValidated")
            Else
                TxtBoxHelperApp2Path.ForeColor = Color.Red
                TipError.ShowTooltipAt(TxtBoxHelperApp2Path.PointToScreen(New Point(0, TxtBoxHelperApp2Path.Height)), "Invalid Path", SystemIcons.Error.ToBitmap)
            End If
        End If
    End Sub
    Private Sub TxtBoxRandomHistoryUpdateInterval_Validated(sender As Object, e As EventArgs) Handles TxtBoxRandomHistoryUpdateInterval.Validated
        If Not String.IsNullOrEmpty(TxtBoxRandomHistoryUpdateInterval.Text) Then
            Dim interval As Byte
            Try
                interval = CByte(Val(TxtBoxRandomHistoryUpdateInterval.Text))
                If interval > 60 Then
                    interval = 60
                End If
            Catch
                interval = 5
            End Try
            TxtBoxRandomHistoryUpdateInterval.Text = interval.ToString
            TxtBoxRandomHistoryUpdateInterval.SelectAll()
            'Debug.Print("TxtBoxRandomHistoryUpdateInterval_Validated")
            App.Settings.RandomHistoryUpdateInterval = interval
        End If
    End Sub
    Private Sub TxtBoxHistoryUpdateInterval_Validated(sender As Object, e As EventArgs) Handles TxtBoxHistoryUpdateInterval.Validated
        If Not String.IsNullOrEmpty(TxtBoxHistoryUpdateInterval.Text) Then
            Dim interval As Byte
            Try
                interval = CByte(Val(TxtBoxHistoryUpdateInterval.Text))
                If interval > 60 Then
                    interval = 60
                End If
            Catch
                interval = 5
            End Try
            TxtBoxHistoryUpdateInterval.Text = interval.ToString
            TxtBoxHistoryUpdateInterval.SelectAll()
            'Debug.Print("TxtBoxHistoryUpdateInterval_Validated")
            Settings.HistoryUpdateInterval = interval
        End If
    End Sub
    Private Sub TxtBoxHistoryAutoSaveInterval_Validated(sender As Object, e As EventArgs) Handles TxtBoxHistoryAutoSaveInterval.Validated
        If Not String.IsNullOrEmpty(TxtBoxHistoryAutoSaveInterval.Text) Then
            Dim interval As UShort
            Try
                interval = CUShort(Val(TxtBoxHistoryAutoSaveInterval.Text))
                If interval < 1 Then
                    interval = 1
                ElseIf interval > 1440 Then
                    interval = 1440
                End If
            Catch
                interval = 5
            End Try
            TxtBoxHistoryAutoSaveInterval.Text = interval.ToString
            TxtBoxHistoryAutoSaveInterval.SelectAll()
            'Debug.Print("TxtBoxHistoryAutoSaveInterval_Validated")
            Settings.HistoryAutoSaveInterval = interval
            SetHistoryAutoSaveTimer()
        End If
    End Sub
    Private Sub TxtBoxCompanionServerPort_Validated(sender As Object, e As EventArgs) Handles TxtBoxCompanionServerPort.Validated
        Dim value As Integer
        ' TryParse avoids exceptions and keeps things calm
        If Integer.TryParse(TxtBoxCompanionServerPort.Text, value) Then
            ' Validate range (choose the range you want)
            If value >= 1024 AndAlso value <= 49151 Then
                ' Only update if changed
                If Settings.CompanionServerPort <> value Then
                    Settings.CompanionServerPort = value
                    TxtBoxCompanionServerPort.SelectAll()
                    If Settings.EnableCompanionServer Then
                        SetCompanionServer(True)
                        SetCompanionServer()
                    End If
                End If
            Else
                ' Out of range → restore previous value
                TxtBoxCompanionServerPort.Text = Settings.CompanionServerPort.ToString()
                TxtBoxCompanionServerPort.SelectAll()
            End If
        Else
            ' Not a number → restore previous value
            TxtBoxCompanionServerPort.Text = Settings.CompanionServerPort.ToString()
            TxtBoxCompanionServerPort.SelectAll()
        End If
    End Sub
    Private Sub TxtBoxAudioServerPort_Validated(sender As Object, e As EventArgs) Handles TxtBoxAudioServerPort.Validated
        Dim value As Integer
        ' TryParse avoids exceptions and keeps things calm
        If Integer.TryParse(TxtBoxAudioServerPort.Text, value) Then
            ' Validate range (choose the range you want)
            If value >= 1024 AndAlso value <= 49151 Then
                ' Only update if changed
                If Settings.AudioStreamingPort <> value Then
                    Settings.AudioStreamingPort = value
                    TxtBoxAudioServerPort.SelectAll()
                    App.StopAudioStreaming()
                    App.StartAudioStreaming()
                End If
            Else
                ' Out of range → restore previous value
                TxtBoxAudioServerPort.Text = Settings.AudioStreamingPort.ToString()
                TxtBoxAudioServerPort.SelectAll()
            End If
        Else
            ' Not a number → restore previous value
            TxtBoxAudioServerPort.Text = Settings.AudioStreamingPort.ToString()
            TxtBoxAudioServerPort.SelectAll()
        End If
    End Sub
    Private Sub TxtBoxScrobbleLBToken_Validated(sender As Object, e As EventArgs) Handles TxtBoxScrobbleLBToken.Validated
        If Not String.IsNullOrWhiteSpace(TxtBoxScrobbleLBToken.Text) Then
            App.Settings.ScrobbleListenBrainzToken = TxtBoxScrobbleLBToken.Text.Trim()
        End If
    End Sub
    Private Sub LLblScrobbleLBGetToken_LinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs) Handles LLblScrobbleLBGetToken.LinkClicked
        Process.Start(New ProcessStartInfo("https://listenbrainz.org/settings/") With {.UseShellExecute = True})
    End Sub
    Private Sub ChkBoxVolumeBoost_Click(sender As Object, e As EventArgs) Handles ChkBoxVolumeBoost.Click
        If ChkBoxVolumeBoost.Checked Then
            App.Settings.AudioOutputModule = App.AudioOutputModuleTypes.DirectSound
        Else
            App.Settings.AudioOutputModule = App.AudioOutputModuleTypes.WASAPI
            App.FrmPlayer.EnforcePlayerVolume()
            App.FrmPlayer.SwitchAudioOutputEngine()
        End If
    End Sub
    Private Sub CkBoxShowNowPlayingToast_Click(sender As Object, e As EventArgs) Handles CkBoxShowNowPlayingToast.Click
        App.Settings.ShowNowPlayingToast = Not App.Settings.ShowNowPlayingToast
        If App.Settings.ShowNowPlayingToast Then
            GrBoxShowNowPlayingToast.Enabled = True
        Else
            GrBoxShowNowPlayingToast.Enabled = False
        End If
    End Sub
    Private Sub CkBoxPlayerShowMeterHoro_Click(sender As Object, e As EventArgs) Handles CkBoxPlayerShowMeterHoro.Click
        App.Settings.PlayerMetersShowHorizontal = Not App.Settings.PlayerMetersShowHorizontal
        FrmPlayer.SetTimerMeter()
        FrmPlayer.ShowMedia()
    End Sub
    Private Sub CkBoxPlayerShowMeterVert_Click(sender As Object, e As EventArgs) Handles CkBoxPlayerShowMeterVert.Click
        App.Settings.PlayerMetersShowVertical = Not App.Settings.PlayerMetersShowVertical
        FrmPlayer.SetTimerMeter()
        FrmPlayer.ShowMedia()
    End Sub
    Private Sub CkBoxScrobbleEnabled_Click(sender As Object, e As EventArgs) Handles CkBoxScrobbleEnabled.Click
        App.Settings.ScrobbleEnabled = Not App.Settings.ScrobbleEnabled
        SetScrobbleState()
    End Sub
    Private Sub CkBoxScrobbleLBEnabled_Click(sender As Object, e As EventArgs) Handles CkBoxScrobbleLBEnabled.Click
        App.Settings.ScrobbleListenBrainzEnabled = Not App.Settings.ScrobbleListenBrainzEnabled
        SetScrobbleState()
    End Sub
    Private Sub CkBoxScrobbleLBNowPlaying_Click(sender As Object, e As EventArgs) Handles CkBoxScrobbleLBNowPlaying.Click
        App.Settings.ScrobbleListenBrainzNowPlaying = Not App.Settings.ScrobbleListenBrainzNowPlaying
        SetScrobbleState()
    End Sub
    Private Sub CkBoxPlaylistRemoveSpacesClick(sender As Object, e As EventArgs) Handles CkBoxPlaylistRemoveSpaces.Click
        App.Settings.PlaylistTitleRemoveSpaces = Not App.Settings.PlaylistTitleRemoveSpaces
    End Sub
    Private Sub CkBoxSearchSubFoldersClick(sender As Object, e As EventArgs) Handles CkBoxLibrarySearchSubFolders.Click
        Settings.LibrarySearchSubFolders = Not Settings.LibrarySearchSubFolders
    End Sub
    Private Sub CkBoxWatchFolders_Click(sender As Object, e As EventArgs) Handles CkBoxWatchFolders.Click
        App.Settings.WatcherEnabled = Not App.Settings.WatcherEnabled
        App.SetWatchers()
    End Sub
    Private Sub CkBoxWatchFoldersUpdateLibrary_Click(sender As Object, e As EventArgs) Handles CkBoxWatchFoldersUpdateLibrary.Click
        App.Settings.WatcherUpdateLibrary = Not App.Settings.WatcherUpdateLibrary
    End Sub
    Private Sub CkBoxWatchFoldersUpdatePlaylist_Click(sender As Object, e As EventArgs) Handles CkBoxWatchFoldersUpdatePlaylist.Click
        App.Settings.WatcherUpdatePlaylist = Not App.Settings.WatcherUpdatePlaylist
    End Sub
    Private Sub CkBoxSaveWindowMetricsClick(sender As Object, e As EventArgs) Handles CkBoxSaveWindowMetrics.Click
        Settings.SaveWindowMetrics = Not Settings.SaveWindowMetrics
    End Sub
    Private Sub CkBoxSuspendOnSessionChange_Click(sender As Object, e As EventArgs) Handles CkBoxSuspendOnSessionChange.Click
        Settings.SuspendOnSessionChange = Not Settings.SuspendOnSessionChange
    End Sub
    Private Sub CkBoxShowTrayIcon_Click(sender As Object, e As EventArgs) Handles CkBoxShowTrayIcon.Click
        App.Settings.ShowTrayIcon = Not App.Settings.ShowTrayIcon
        App.SetNIApp()
    End Sub
    Private Sub CkBoxMinimizeToTray_Click(sender As Object, e As EventArgs) Handles CkBoxMinimizeToTray.Click, CkBoxMinimizeToTray.Click
        App.Settings.MinimizeToTray = CkBoxMinimizeToTray.Checked
    End Sub
    Private Sub CkBoxEnableCompanionServer_Click(sender As Object, e As EventArgs) Handles CkBoxEnableCompanionServer.Click
        Settings.EnableCompanionServer = Not Settings.EnableCompanionServer
        Select Case Settings.EnableCompanionServer
            Case True
                LblCompanionServerPort.Enabled = True
                TxtBoxCompanionServerPort.Enabled = True
            Case False
                LblCompanionServerPort.Enabled = False
                TxtBoxCompanionServerPort.Enabled = False
        End Select
        SetCompanionServer()
    End Sub
    Private Sub ChkBoxEnableAudioServer_Click(sender As Object, e As EventArgs) Handles ChkBoxEnableAudioServer.Click
        Settings.EnableAudioStreaming = Not Settings.EnableAudioStreaming
        Select Case Settings.EnableAudioStreaming
            Case True
                LblAudioServerBitrate.Enabled = True
                CoBoxAudioServerBitrate.Enabled = True
                LblAudioServerPort.Enabled = True
                TxtBoxAudioServerPort.Enabled = True
            Case False
                LblAudioServerBitrate.Enabled = False
                CoBoxAudioServerBitrate.Enabled = False
                LblAudioServerPort.Enabled = False
                TxtBoxAudioServerPort.Enabled = False
        End Select
        App.StopAudioStreaming()
        App.StartAudioStreaming()
        App.FrmPlayer.SetPlaylistStatus()
    End Sub
    Private Sub ChkBoxEnableVoiceCommands_Click(sender As Object, e As EventArgs) Handles ChkBoxEnableVoiceCommands.Click
        App.Settings.EnableVoiceCommands = Not App.Settings.EnableVoiceCommands
        Select Case App.Settings.EnableVoiceCommands
            Case True
                App.InitializeVoiceEngine()
                App.FrmPlayer.InitializeVoice()
            Case False
                App.FrmPlayer.StopVoice()
                App.ShutdownVoiceEngine()
        End Select
        SetVoiceSettingsState()
    End Sub
    Private Sub ChkBoxEnableVoicePushToTalk_Click(sender As Object, e As EventArgs) Handles ChkBoxEnableVoicePushToTalk.Click
        App.Settings.VoicePushToTalk = Not App.Settings.VoicePushToTalk
        SetVoiceSettingsState()
    End Sub
    Private Sub LBPlaylists_KeyDown(sender As Object, e As KeyEventArgs) Handles LBPlaylists.KeyDown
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
                Case Keys.Escape
                Case Keys.End
                Case Keys.Up
                Case Keys.Left
                Case Keys.Right
                Case Keys.Space
                Case Keys.OemQuestion
                Case Keys.PageUp
                Case Keys.PageDown
                Case Keys.Home
                Case Keys.Delete
                    PlaylistsRemove()
                Case Keys.Insert
            End Select
        End If
    End Sub
    Private Sub LBPlaylists_MouseDown(sender As Object, e As MouseEventArgs) Handles LBPlaylists.MouseDown
        If e.Button = MouseButtons.Right Then
            LBPlaylists.SelectedIndex = LBPlaylists.IndexFromPoint(e.X, e.Y)
        End If
    End Sub
    Private Sub LBLibrarySearchFoldersKeyDown(sender As Object, e As KeyEventArgs) Handles LBLibrarySearchFolders.KeyDown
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
                Case Keys.Escape
                Case Keys.End
                Case Keys.Up
                Case Keys.Left
                Case Keys.Right
                Case Keys.Space
                Case Keys.OemQuestion
                Case Keys.PageUp
                Case Keys.PageDown
                Case Keys.Home
                Case Keys.Delete
                    LibrarySearchFoldersRemove()
                Case Keys.Insert
            End Select
        End If
    End Sub
    Private Sub LBLibrarySearchFoldersMouseDown(sender As Object, e As MouseEventArgs) Handles LBLibrarySearchFolders.MouseDown
        If e.Button = MouseButtons.Right Then
            LBLibrarySearchFolders.SelectedIndex = LBLibrarySearchFolders.IndexFromPoint(e.X, e.Y)
        End If
    End Sub
    Private Sub CMPlaylists_Opening(sender As Object, e As System.ComponentModel.CancelEventArgs) Handles CMPlaylists.Opening
        CMIPlaylistsMoveUp.Enabled = False
        CMIPlaylistsMoveDown.Enabled = False
        If LBPlaylists.SelectedItems.Count = 0 Then
            CMIPlaylistsEdit.Enabled = False
            CMIPlaylistsRemove.Enabled = False
            CMIPlaylistsMoveUp.Enabled = False
            CMIPlaylistsMoveDown.Enabled = False
        ElseIf LBPlaylists.SelectedItems.Count = 1 Then
            If LBPlaylists.SelectedIndices(0) >= 1 Then
                CMIPlaylistsMoveUp.Enabled = True
            End If
            If LBPlaylists.SelectedIndices(0) <= LBPlaylists.Items.Count - 2 Then
                CMIPlaylistsMoveDown.Enabled = True
            End If
        Else
            CMIPlaylistsEdit.Enabled = True
            If LBPlaylists.Items.Count = 1 Then
                CMIPlaylistsRemove.Enabled = False
            Else
                CMIPlaylistsRemove.Enabled = True
            End If
            CMIPlaylistsMoveUp.Enabled = True
            CMIPlaylistsMoveDown.Enabled = True
        End If

    End Sub
    Private Sub CMIPlaylistsAdd_Click(sender As Object, e As EventArgs) Handles CMIPlaylistsAdd.Click
        PlaylistsAdd()
    End Sub
    Private Sub CMIPlaylistsEdit_Click(sender As Object, e As EventArgs) Handles CMIPlaylistsEdit.Click
        PlaylistsEdit()
    End Sub
    Private Sub CMIPlaylistsRemove_Click(sender As Object, e As EventArgs) Handles CMIPlaylistsRemove.Click
        PlaylistsRemove()
    End Sub
    Private Sub CMIPlaylistsMoveUp_Click(sender As Object, e As EventArgs) Handles CMIPlaylistsMoveUp.Click
        PlaylistsMove(-1)
    End Sub
    Private Sub CMIPlaylistsMoveDown_Click(sender As Object, e As EventArgs) Handles CMIPlaylistsMoveDown.Click
        PlaylistsMove(1)
    End Sub
    Private Sub CMLibrarySearchFolders_Opening(sender As Object, e As System.ComponentModel.CancelEventArgs)
        If LBLibrarySearchFolders.SelectedItems.Count = 0 Then
            CMILibrarySearchFoldersRemove.Enabled = False
        Else
            CMILibrarySearchFoldersRemove.Enabled = True
        End If
    End Sub
    Private Sub CMILibrarySearchFoldersAddClick(sender As Object, e As EventArgs)
        LibrarySearchFoldersAdd()
    End Sub
    Private Sub CMILibrarySearchFoldersRemoveClick(sender As Object, e As EventArgs)
        LibrarySearchFoldersRemove()
    End Sub

    ' Methods
    Private Sub ShowPlaylists()
        LBPlaylists.DataSource = Nothing
        LBPlaylists.DataSource = App.Settings.Playlists
    End Sub
    Private Sub PlaylistsAdd()
        Dim newName As String = InputDialog.ShowDialog("Add Playlist", "Enter a name for the new playlist:")
        If Not String.IsNullOrEmpty(newName) Then
            newName = newName.Trim()
            ' Check for duplicates
            If App.Settings.Playlists.Contains(newName, StringComparer.OrdinalIgnoreCase) Then
                App.ShowToast("Duplicate Name", "A playlist with that name already exists.")
                LBPlaylists.Focus()
                Return
            End If
            App.Settings.Playlists.Add(newName)
            _playlistsDirty = True
            ShowPlaylists()
            LBPlaylists.SelectedItem = newName
            LBPlaylists.Focus()
        End If
    End Sub
    Private Sub PlaylistsEdit()
        If LBPlaylists.SelectedIndex = -1 Then Return

        Dim oldName As String = LBPlaylists.SelectedItem.ToString()
        Dim newName As String = InputDialog.ShowDialog("Rename Playlist", "Enter a new name:", oldName)
        If Not String.IsNullOrEmpty(newName) Then
            newName = newName.Trim()
            If String.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase) Then
                Return ' No change made
            End If
            ' Check for duplicates
            If App.Settings.Playlists.Contains(newName, StringComparer.OrdinalIgnoreCase) Then
                App.ShowToast("Duplicate Name", "A playlist with that name already exists.")
                LBPlaylists.Focus()
                Return
            End If
            Dim index As Integer = LBPlaylists.SelectedIndex
            App.Settings.Playlists(index) = newName
            _playlistsDirty = True
            ShowPlaylists()
            LBPlaylists.SelectedItem = newName
            LBPlaylists.Focus()

            Dim oldPath As String = App.GetPlaylistPath(oldName) ' Gets "playlist.xml" if oldName is "Default"
            Dim newPath As String = App.GetPlaylistPath(newName) ' Gets "[NewName].xml"
            ' 1. Move/Rename the file on disk if it exists
            If My.Computer.FileSystem.FileExists(oldPath) Then
                ' If the new target file already exists, handle it or overwrite
                If My.Computer.FileSystem.FileExists(newPath) Then
                    My.Computer.FileSystem.DeleteFile(newPath)
                End If
                My.Computer.FileSystem.MoveFile(oldPath, newPath)
            End If
            ' 2. Transfer sort states in dictionary
            If App.Settings.PlaylistSorts.ContainsKey(oldName) Then
                App.Settings.PlaylistSorts(newName) = App.Settings.PlaylistSorts(oldName)
                App.Settings.PlaylistSorts.Remove(oldName)
                App.Settings.SaveSortStates()
            End If

        End If
    End Sub
    Private Sub PlaylistsRemove()
        If LBPlaylists.SelectedIndex = -1 Then Return
        ' 1. Guardrail: Enforce minimum of one playlist
        If App.Settings.Playlists.Count <= 1 Then
            App.ShowToast("Cannot Delete", "You must keep at least one playlist.")
            LBPlaylists.Focus()
            Return
        End If

        Dim playlistName As String = LBPlaylists.SelectedItem.ToString()

        ' Confirm deletion so they don't accidentally wipe a playlist
        Dim result As DialogResult = ConfirmationDialog.ShowDialog("Confirm Playlist Removal", $"Are you sure you want to remove '{playlistName}' and its saved tracks?")
        If result <> DialogResult.OK Then Return

        ' Remove from the List
        App.Settings.Playlists.Remove(playlistName)
        _playlistsDirty = True
        ShowPlaylists()

        ' Select the first item so the selection doesn't drop to -1 awkwardly
        If LBPlaylists.Items.Count > 0 Then
            LBPlaylists.SelectedIndex = 0
        End If
        LBPlaylists.Focus()

        ' Delete the XML file from disk (handles "Default" legacy path too via GetPlaylistPath)
        Dim filePath As String = App.GetPlaylistPath(playlistName)
        If My.Computer.FileSystem.FileExists(filePath) Then
            Try
                My.Computer.FileSystem.DeleteFile(filePath)
            Catch ex As Exception
                Skye.Common.Log.Write("Error Deleting Playlist File: " & ex.ToString)
            End Try
        End If

        ' Clean up sort states from the dictionary
        If App.Settings.PlaylistSorts.ContainsKey(playlistName) Then
            App.Settings.PlaylistSorts.Remove(playlistName)
            App.Settings.SaveSortStates()
        End If

    End Sub
    Private Sub PlaylistsMove(direction As Integer)
        If LBPlaylists.SelectedIndices.Count <> 1 Then Return
        Dim currentIndex As Integer = LBPlaylists.SelectedIndices(0)
        Dim newIndex As Integer = currentIndex + direction
        If newIndex < 0 OrElse newIndex >= LBPlaylists.Items.Count Then Return
        Dim playlistName As String = LBPlaylists.Items(currentIndex).ToString()

        App.Settings.Playlists.RemoveAt(currentIndex)
        App.Settings.Playlists.Insert(newIndex, playlistName)
        _playlistsDirty = True

        ShowPlaylists()
        LBPlaylists.SelectedIndex = newIndex
        App.Settings.Save()
    End Sub
    Private Sub LibrarySearchFoldersAdd()
        Dim r As DialogResult = UIFolderBrowser.ShowDialog(Me)
        If r = DialogResult.OK And Not UIFolderBrowser.SelectedPath = String.Empty And Not LBLibrarySearchFolders.Items.Contains(UIFolderBrowser.SelectedPath) Then
            LBLibrarySearchFolders.Items.Add(UIFolderBrowser.SelectedPath)
            SetLibrarySearchFolders()
        End If
        LBLibrarySearchFolders.Focus()
    End Sub
    Private Sub LibrarySearchFoldersRemove()
        If LBLibrarySearchFolders.SelectedItems.Count = 1 Then
            LBLibrarySearchFolders.Items.RemoveAt(LBLibrarySearchFolders.SelectedIndex)
            SetLibrarySearchFolders()
        End If
    End Sub
    Private Sub SetLibrarySearchFolders()
        App.Settings.LibrarySearchFolders.Clear()
        For Each item In LBLibrarySearchFolders.Items
            App.Settings.LibrarySearchFolders.Add(item.ToString)
        Next
        App.SetWatchers()
    End Sub
    Private Sub SetPrunePlaylistButtonText()
        BtnPrunePlaylist.Text = BtnPrunePlaylist.Text.TrimEnd(App.TrimEndSearch) + " (" + App.FrmPlayer.LVPlaylist.Items.Count.ToString + ")"
        BtnPrunePlaylist.Enabled = (App.FrmPlayer.LVPlaylist.Items.Count > 0)
    End Sub
    Private Sub SetPruneHistoryButtonText()
        BtnHistoryPrune.Text = BtnHistoryPrune.Text.TrimEnd(App.TrimEndSearch) + " (" + App.History.Count.ToString + ")"
        BtnHistoryPrune.Enabled = (App.History.Count > 0)
        BtnHistorySaveNow.Enabled = (App.History.Count > 0)
    End Sub
    Private Sub SetVisualizerSettingsPage()
        PanelVisualizers.Controls.Clear()
        Select Case App.Settings.Visualizer
            Case "Rainbow Bar"
                Dim c As New OptionsRainbowBar With {
                    .Dock = DockStyle.Fill}
                PanelVisualizers.Controls.Add(c)
            Case "Classic Spectrum Analyzer"
                Dim c As New OptionsClassicSpectrumAnalyzer With {
                    .Dock = DockStyle.Fill}
                PanelVisualizers.Controls.Add(c)
            Case "Circular Spectrum"
                Dim c As New OptionsCircularSpectrum With {
                    .Dock = DockStyle.Fill}
                PanelVisualizers.Controls.Add(c)
            Case "Waveform"
                Dim c As New OptionsWaveform With {
                    .Dock = DockStyle.Fill}
                PanelVisualizers.Controls.Add(c)
            Case "Oscilloscope"
                Dim c As New OptionsOscilloscope With {
                    .Dock = DockStyle.Fill}
                PanelVisualizers.Controls.Add(c)
            Case "Fractal Cloud"
                Dim c As New OptionsFractalCloud With {
                    .Dock = DockStyle.Fill}
                PanelVisualizers.Controls.Add(c)
            Case "Hyperspace Tunnel"
                Dim c As New OptionsHyperspaceTunnel With {
                    .Dock = DockStyle.Fill}
                PanelVisualizers.Controls.Add(c)
            Case "Star Field"
                Dim c As New OptionsStarField With {
                    .Dock = DockStyle.Fill}
                PanelVisualizers.Controls.Add(c)
            Case "Particle Nebula"
                Dim c As New OptionsParticleNebula With {
                    .Dock = DockStyle.Fill}
                PanelVisualizers.Controls.Add(c)
        End Select
    End Sub
    Private Sub SetVoiceSettingsState()
        If App.Settings.EnableVoiceCommands Then
            ChkBoxEnableVoicePushToTalk.Enabled = True
            If App.Settings.VoicePushToTalk Then
                TxtBoxVoicePushToTalk.Enabled = True
            Else
                TxtBoxVoicePushToTalk.Enabled = False
            End If
        Else
            ChkBoxEnableVoicePushToTalk.Enabled = False
            TxtBoxVoicePushToTalk.Enabled = False
        End If
    End Sub
    Friend Sub UpdateCompanionServerTooltip()
        TipOptions.HideTooltip()
        Dim ip As String = App.GetServerIPv4()
        TipOptions.SetText(CkBoxEnableCompanionServer,
            $"Enable or Disable the Companion App Server{vbCr}" &
            $"The Companion Server is currently {If(App.CompanionServerRunning, "ENABLED", "DISABLED")} on {ip}")
    End Sub
    Private Sub SetScrobbleState()
        If App.Settings.ScrobbleEnabled Then
            CkBoxScrobbleLBEnabled.Enabled = True
            If App.Settings.ScrobbleListenBrainzEnabled Then
                CkBoxScrobbleLBNowPlaying.Enabled = True
                LblScrobbleLBToken.Enabled = True
                LLblScrobbleLBGetToken.Enabled = True
                TxtBoxScrobbleLBToken.Enabled = True
            Else
                CkBoxScrobbleLBNowPlaying.Enabled = False
                LblScrobbleLBToken.Enabled = False
                LLblScrobbleLBGetToken.Enabled = False
                TxtBoxScrobbleLBToken.Enabled = False
            End If
        Else
            CkBoxScrobbleLBEnabled.Enabled = False
            CkBoxScrobbleLBNowPlaying.Enabled = False
            LblScrobbleLBToken.Enabled = False
            LLblScrobbleLBGetToken.Enabled = False
            TxtBoxScrobbleLBToken.Enabled = False
        End If
    End Sub
    Private Sub CheckMove(ByRef location As Point)
        If location.X + Me.Width > My.Computer.Screen.WorkingArea.Right Then location.X = My.Computer.Screen.WorkingArea.Right - Me.Width + App.AdjustScreenBoundsDialogWindow
        If location.Y + Me.Height > My.Computer.Screen.WorkingArea.Bottom Then location.Y = My.Computer.Screen.WorkingArea.Bottom - Me.Height + App.AdjustScreenBoundsDialogWindow
        If location.X < My.Computer.Screen.WorkingArea.Left Then location.X = My.Computer.Screen.WorkingArea.Left - App.AdjustScreenBoundsDialogWindow
        If location.Y < App.AdjustScreenBoundsDialogWindow Then location.Y = My.Computer.Screen.WorkingArea.Top
    End Sub
    Private Sub SetAccentColor()
        Static c As Color
        SuspendLayout()
        If App.CurrentTheme.IsAccent Then
            c = App.GetAccentColor()
            BackColor = c
            GrBoxTime.BackColor = c
            GrBoxShowNowPlayingToast.BackColor = c
            RadBtnRemaining.BackColor = c
            ChkBoxVolumeBoost.BackColor = c
            CkBoxShowNowPlayingToast.BackColor = c
            CkBoxPlayerShowMeterHoro.BackColor = c
            CkBoxPlayerShowMeterVert.BackColor = c
            CkBoxScrobbleEnabled.BackColor = c
            CkBoxScrobbleLBEnabled.BackColor = c
            CkBoxScrobbleLBNowPlaying.BackColor = c
            CkBoxLibrarySearchSubFolders.BackColor = c
            CkBoxWatchFolders.BackColor = c
            CkBoxWatchFoldersUpdateLibrary.BackColor = c
            CkBoxWatchFoldersUpdatePlaylist.BackColor = c
            CkBoxShowTrayIcon.BackColor = c
            CkBoxMinimizeToTray.BackColor = c
            CkBoxEnableCompanionServer.BackColor = c
            ChkBoxEnableAudioServer.BackColor = c
            ChkBoxEnableVoiceCommands.BackColor = c
            ChkBoxEnableVoicePushToTalk.BackColor = c
            TCOptions.TabPanelBackColor = c
        End If
        ResumeLayout()
        'Debug.Print("Options Accent Color Set")
    End Sub
    Private Sub ApplyAccentForCurrentVisualizerSettingsPanel()
        If PanelVisualizers.Controls.Count = 0 Then Exit Sub

        Dim current = PanelVisualizers.Controls(0)
        Dim accentable = TryCast(current, IAccentable)
        accentable?.SetAccentColor()

    End Sub
    Private Sub SetTheme()
        Static forecolor As Color
        SuspendLayout()
        If App.CurrentTheme.IsAccent Then
            forecolor = App.CurrentTheme.AccentTextColor
        Else
            BackColor = App.CurrentTheme.BackColor
            GrBoxTime.BackColor = App.CurrentTheme.BackColor
            GrBoxShowNowPlayingToast.BackColor = App.CurrentTheme.BackColor
            RadBtnRemaining.BackColor = App.CurrentTheme.BackColor
            ChkBoxVolumeBoost.BackColor = App.CurrentTheme.BackColor
            CkBoxShowNowPlayingToast.BackColor = App.CurrentTheme.BackColor
            CkBoxPlayerShowMeterHoro.BackColor = App.CurrentTheme.BackColor
            CkBoxPlayerShowMeterVert.BackColor = App.CurrentTheme.BackColor
            CkBoxScrobbleEnabled.BackColor = App.CurrentTheme.BackColor
            CkBoxScrobbleLBEnabled.BackColor = App.CurrentTheme.BackColor
            CkBoxScrobbleLBNowPlaying.BackColor = App.CurrentTheme.BackColor
            CkBoxLibrarySearchSubFolders.BackColor = App.CurrentTheme.BackColor
            CkBoxWatchFolders.BackColor = App.CurrentTheme.BackColor
            CkBoxWatchFoldersUpdateLibrary.BackColor = App.CurrentTheme.BackColor
            CkBoxWatchFoldersUpdatePlaylist.BackColor = App.CurrentTheme.BackColor
            CkBoxShowTrayIcon.BackColor = App.CurrentTheme.BackColor
            CkBoxMinimizeToTray.BackColor = App.CurrentTheme.BackColor
            CkBoxEnableCompanionServer.BackColor = App.CurrentTheme.BackColor
            ChkBoxEnableAudioServer.BackColor = App.CurrentTheme.BackColor
            ChkBoxEnableVoiceCommands.BackColor = App.CurrentTheme.BackColor
            ChkBoxEnableVoicePushToTalk.BackColor = App.CurrentTheme.BackColor
            TCOptions.TabPanelBackColor = App.CurrentTheme.BackColor
            forecolor = App.CurrentTheme.TextColor
        End If
        TCOptions.ActiveTabColor = App.CurrentTheme.ButtonBackColor
        TCOptions.ActiveTabForeColor = App.CurrentTheme.ButtonTextColor
        TCOptions.InactiveTabColor = App.CurrentTheme.ControlBackColor
        TCOptions.InActiveTabForeColor = forecolor
        CoBoxPlayMode.BackColor = App.CurrentTheme.ControlBackColor
        CoBoxPlayMode.ForeColor = App.CurrentTheme.TextColor
        CoBoxPlaylistDefaultAction.BackColor = App.CurrentTheme.ControlBackColor
        CoBoxPlaylistDefaultAction.ForeColor = App.CurrentTheme.TextColor
        CoBoxPlaylistSearchAction.BackColor = App.CurrentTheme.ControlBackColor
        CoBoxPlaylistSearchAction.ForeColor = App.CurrentTheme.TextColor
        CoBoxTheme.BackColor = App.CurrentTheme.ControlBackColor
        CoBoxTheme.ForeColor = App.CurrentTheme.TextColor
        CoBoxPlaylistTitleFormat.BackColor = App.CurrentTheme.ControlBackColor
        CoBoxPlaylistTitleFormat.ForeColor = App.CurrentTheme.TextColor
        CoBoxVisualizers.BackColor = App.CurrentTheme.ControlBackColor
        CoBoxVisualizers.ForeColor = App.CurrentTheme.TextColor
        CoBoxAudioServerBitrate.BackColor = App.CurrentTheme.ControlBackColor
        CoBoxAudioServerBitrate.ForeColor = App.CurrentTheme.TextColor
        TxtBoxPlaylistTitleSeparator.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxPlaylistTitleSeparator.ForeColor = App.CurrentTheme.TextColor
        TxtBoxPlaylistVideoIdentifier.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxPlaylistVideoIdentifier.ForeColor = App.CurrentTheme.TextColor
        TxtBoxStatusMessageDisplayTime.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxStatusMessageDisplayTime.ForeColor = App.CurrentTheme.TextColor
        LBPlaylists.BackColor = App.CurrentTheme.ControlBackColor
        LBPlaylists.ForeColor = App.CurrentTheme.TextColor
        LBLibrarySearchFolders.BackColor = App.CurrentTheme.ControlBackColor
        LBLibrarySearchFolders.ForeColor = App.CurrentTheme.TextColor
        TxtBoxHelperApp1Name.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxHelperApp1Name.ForeColor = App.CurrentTheme.TextColor
        TxtBoxHelperApp1Path.BackColor = App.CurrentTheme.ControlBackColor
        If Not TxtBoxHelperApp1Path.ForeColor = Color.Red Then TxtBoxHelperApp1Path.ForeColor = App.CurrentTheme.TextColor
        TxtBoxHelperApp2Name.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxHelperApp2Name.ForeColor = App.CurrentTheme.TextColor
        TxtBoxHelperApp2Path.BackColor = App.CurrentTheme.ControlBackColor
        If Not TxtBoxHelperApp2Path.ForeColor = Color.Red Then TxtBoxHelperApp2Path.ForeColor = App.CurrentTheme.TextColor
        BtnLibrarySearchFoldersAdd.BackColor = App.CurrentTheme.ButtonBackColor
        BtnHelperApp1.BackColor = App.CurrentTheme.ButtonBackColor
        BtnHelperApp2.BackColor = App.CurrentTheme.ButtonBackColor
        GrBoxTime.ForeColor = forecolor
        GrBoxShowNowPlayingToast.ForeColor = forecolor
        LblSongPlayMode.ForeColor = forecolor
        LblDefaultPlaylistAction.ForeColor = forecolor
        LblPlaylistSearchAction.ForeColor = forecolor
        LblTheme.ForeColor = forecolor
        LblLibrarySearchFolders.ForeColor = forecolor
        LblPlaylists.ForeColor = forecolor
        LblPlaylistFormatting.ForeColor = forecolor
        LblTitleFormat.ForeColor = forecolor
        LblTitleSeparator.ForeColor = forecolor
        LblVisualizers.ForeColor = forecolor
        LblVideoIdentifier.ForeColor = forecolor
        lblStatusMessageDisplayTime1.ForeColor = forecolor
        lblStatusMessageDisplayTime2.ForeColor = forecolor
        ChkBoxVolumeBoost.ForeColor = forecolor
        CkBoxShowNowPlayingToast.ForeColor = forecolor
        CkBoxPlayerShowMeterHoro.ForeColor = forecolor
        CkBoxPlayerShowMeterVert.ForeColor = forecolor
        CkBoxScrobbleEnabled.ForeColor = forecolor
        CkBoxScrobbleLBEnabled.ForeColor = forecolor
        CkBoxScrobbleLBNowPlaying.ForeColor = forecolor
        CkBoxSaveWindowMetrics.ForeColor = forecolor
        CkBoxShowTrayIcon.ForeColor = forecolor
        CkBoxMinimizeToTray.ForeColor = forecolor
        CkBoxSuspendOnSessionChange.ForeColor = forecolor
        CkBoxLibrarySearchSubFolders.ForeColor = forecolor
        CkBoxWatchFolders.ForeColor = forecolor
        CkBoxWatchFoldersUpdateLibrary.ForeColor = forecolor
        CkBoxWatchFoldersUpdatePlaylist.ForeColor = forecolor
        CkBoxPlaylistRemoveSpaces.ForeColor = forecolor
        CkBoxEnableCompanionServer.ForeColor = forecolor
        ChkBoxEnableAudioServer.ForeColor = forecolor
        ChkBoxEnableVoiceCommands.ForeColor = forecolor
        ChkBoxEnableVoicePushToTalk.ForeColor = forecolor
        LblHelperApp1Name.ForeColor = forecolor
        LblHelperApp1Path.ForeColor = forecolor
        LblHelperApp2Name.ForeColor = forecolor
        LblHelperApp2Path.ForeColor = forecolor
        LblRandomHistoryUpdateInterval1.ForeColor = forecolor
        LblRandomHistoryUpdateInterval2.ForeColor = forecolor
        LblHistoryUpdateInterval1.ForeColor = forecolor
        LblHistoryUpdateInterval2.ForeColor = forecolor
        LblHistoryAutoSaveInterval1.ForeColor = forecolor
        LblHistoryAutoSaveInterval2.ForeColor = forecolor
        LblCompanionServerPort.ForeColor = forecolor
        LblAudioServerBitrate.ForeColor = forecolor
        LblAudioServerPort.ForeColor = forecolor
        LblScrobbleLBToken.ForeColor = forecolor
        TxtBoxVoicePushToTalk.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxVoicePushToTalk.ForeColor = forecolor
        TxtBoxRandomHistoryUpdateInterval.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxRandomHistoryUpdateInterval.ForeColor = App.CurrentTheme.TextColor
        TxtBoxHistoryUpdateInterval.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxHistoryUpdateInterval.ForeColor = App.CurrentTheme.TextColor
        TxtBoxHistoryAutoSaveInterval.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxHistoryAutoSaveInterval.ForeColor = App.CurrentTheme.TextColor
        TxtBoxCompanionServerPort.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxCompanionServerPort.ForeColor = App.CurrentTheme.TextColor
        TxtBoxAudioServerPort.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxAudioServerPort.ForeColor = App.CurrentTheme.TextColor
        TxtBoxScrobbleLBToken.BackColor = App.CurrentTheme.ControlBackColor
        TxtBoxScrobbleLBToken.ForeColor = App.CurrentTheme.TextColor
        BtnHistoryDBMaintenance.BackColor = App.CurrentTheme.ButtonBackColor
        BtnHistoryDBMaintenance.ForeColor = App.CurrentTheme.ButtonTextColor
        BtnPrunePlaylist.BackColor = App.CurrentTheme.ButtonBackColor
        BtnPrunePlaylist.ForeColor = App.CurrentTheme.ButtonTextColor
        BtnHistorySaveNow.BackColor = App.CurrentTheme.ButtonBackColor
        BtnHistorySaveNow.ForeColor = App.CurrentTheme.ButtonTextColor
        BtnHistoryPrune.BackColor = App.CurrentTheme.ButtonBackColor
        BtnHistoryPrune.ForeColor = App.CurrentTheme.ButtonTextColor
        TipOptions.BackColor = App.CurrentTheme.BackColor
        TipOptions.ForeColor = App.CurrentTheme.TextColor
        TipOptions.BorderColor = App.CurrentTheme.ButtonBackColor
        TipError.BackColor = App.CurrentTheme.BackColor
        TipError.ForeColor = App.CurrentTheme.TextColor
        TipError.BorderColor = App.CurrentTheme.ButtonBackColor
        ResumeLayout()
        'Debug.Print("Options Theme Set")
    End Sub
    Private Sub ReThemeMenus()
        App.ThemeMenu(CMPlaylists)
        App.ThemeMenu(CMLibrarySearchFolders)
        App.ThemeMenu(CMTxtBox)
    End Sub

End Class