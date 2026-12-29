Imports System.ComponentModel
Imports System.Data.SQLite
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Net.Sockets
Imports System.Speech.Recognition
Imports System.Text
Imports System.Text.Json
Imports System.Threading
Imports System.Xml.Serialization
Imports Microsoft.Win32
Imports NAudio.CoreAudioApi
Imports Skye.Common
Imports Skye.UI
Imports SkyeMusic.My.App
Imports Syncfusion.Windows.Forms.Tools.CheckedChangedEventArgs

Namespace My

    Public Module App

        ' DECLARATIONS
        Public Enum AudioOutputModuleTypes
            DirectSound
            WASAPI
        End Enum
        Friend Enum PlaylistTitleFormats 'When modifying, update Options form.
            UseFilename
            Song
            SongGenre
            SongArtist
            SongArtistAlbum
            SongAlbumArtist
            SongArtistGenre
            SongGenreArtist
            SongArtistAlbumGenre
            SongAlbumArtistGenre
            SongGenreArtistAlbum
            ArtistSong
            ArtistSongAlbum
            ArtistAlbumSong
            ArtistGenreSong
            ArtistSongGenre
            ArtistSongAlbumGenre
            ArtistGenreSongAlbum
            AlbumSongArtist
            AlbumArtistSong
            AlbumGenreSongArtist
            AlbumGenreArtistSong
            AlbumSongArtistGenre
            AlbumArtistSongGenre
            GenreSong
            GenreSongArtist
            GenreArtistSong
            GenreAlbumSongArtist
            GenreAlbumArtistSong
            GenreSongArtistAlbum
            GenreSongAlbumArtist
        End Enum
        Friend Enum PlayModes
            None
            Repeat
            Linear
            Random
        End Enum
        Friend Enum PlayTriggers
            Manual
            Repeat
            Linear
            Random
        End Enum
        Friend Enum PlayStates
            Playing
            Paused
            Stopped
        End Enum
        Friend Enum PlaylistActions
            Play
            Queue
            SelectOnly
        End Enum
        Friend Enum FormatFileSizeUnits
            Auto
            Bytes
            KiloBytes
            MegaBytes
            GigaBytes
        End Enum
        Public Enum MediaSourceTypes
            File
            Stream
            AudioCD
        End Enum
        Public Enum AudioStreamBitrate
            Low = 128       ' Low bitrate for live streams, typically used for lower quality audio streaming or weak wi-fi.
            Medium = 192    ' Medium bitrate for live streams, typically used for standard quality audio streaming, good default.
            High = 256      ' High bitrate for live streams, typically used for higher quality audio streaming, very crisp.
            Max = 320       ' Max bitrate for live streams, typically used for the highest quality audio streaming.
        End Enum
        <XmlRoot("ArrayOfPlaylistItemType"), XmlType("PlaylistItemType")> ' Keep this attribute to ensure backward compatibility with older versions of the application that used PlaylistItemType for playlist saving.
        Public Structure PlaylistTrackType ' For Playlist Saving/Loading
            Public Title As String
            Public Path As String
            Public Excluded As Boolean ' Excluded indicates whether the track is excluded from playback or Import/Export. Excluded tracks are not played or exported, but they remain in the playlist for reference.
        End Structure
        Public Structure PlaylistItemType ' For Import/Export of Playlist Items
            Public Title As String
            Public Path As String
        End Structure
        Public Class Song

            Public Property Path As String ' Path to the media.
            Public Property SourceType As MediaSourceTypes = MediaSourceTypes.File ' SourceType indicates the type of media (File, Stream, AudioCD).
            Public Property InLibrary As Boolean ' InLibrary indicates whether the song is part of the library.
            ''' <summary>
            ''' Deprecated. No Longer Used.
            ''' </summary>
            Public Property IsStream As Boolean ' Deprecated. No Longer Used. ' IsStream indicates whether the song is a stream.
            Public Property PlayCount As UShort ' PlayCount is the number of times the song has been played.
            Public Property Added As DateTime ' DateAdded is the date and time when the song was added to the History.
            Public Property FirstPlayed As DateTime ' FirstPlayed is the date and time when the song was first played.
            Public Property LastPlayed As DateTime ' LastPlayed is the date and time when the song was last played.
            Public Property Rating As Byte ' Rating is the rating of the song, from 0 to 5.

            Public Overrides Function ToString() As String
                Dim s As String = String.Empty
                If SourceType = MediaSourceTypes.Stream Then s += "Stream, "
                If Rating > 0 Then s += New String("★"c, Rating) + ", "
                s += PlayCount.ToString()
                If PlayCount = 1 Then
                    s += " Play"
                Else
                    s += " Plays"
                End If
                If Not LastPlayed = Nothing Then s += ", Last Played on " + LastPlayed.ToString()
                Return s
            End Function
            Public Function ToStringFull() As String
                Dim s As String = String.Empty
                If SourceType = MediaSourceTypes.Stream Then s += "Stream, "
                If Rating > 0 Then s += New String("★"c, Rating) + ", "
                s += PlayCount.ToString()
                If PlayCount = 1 Then
                    s += " Play"
                Else
                    s += " Plays"
                End If
                If Not LastPlayed = Nothing Then s += ", Last Played " + LastPlayed.ToString()
                If Not FirstPlayed = Nothing Then s += ", First Played " + FirstPlayed.ToString()
                If Not Added = Nothing Then s += ", Added " + Added.ToString()
                Return s
            End Function

        End Class
        Public Class SongView 'Wrapper for your serialized Song History data to provide easy access to metadata and present on History form
            Public Property Data As Song   'The original serialized Song History data

            'Metadata fields (resolved fresh each time you build SongView)
            Public Property Artist As String
            Public Property Title As String
            Public Property Album As String
            Public Property Genre As String
            Public Property Year As UInteger
            Public Property Duration As TimeSpan

            Public Sub New(s As Song) 'Convenience constructor
                Data = s
                LoadMetadata()
            End Sub
            Public Overrides Function ToString() As String 'For display in lists
                Return $"{Title} - {Artist} ({Album}, {Year})"
            End Function

            Private Sub LoadMetadata()
                Try
                    If Data.SourceType = MediaSourceTypes.Stream Then
                        'For streams, we can't read metadata from a file, so we use the path as the title and leave other fields blank.
                        'Debug.Print("Loading metadata for stream: " + Data.Path)
                        Dim titleFromPlaylist = FrmPlayer.GetPlaylistTitleByPath(Data.Path)
                        If titleFromPlaylist IsNot Nothing Then
                            Title = titleFromPlaylist
                            'Debug.Print("Found title from playlist: " + Title)
                        Else
                            Title = Data.Path   'fallback
                        End If
                        Artist = String.Empty
                        Album = String.Empty
                        Genre = String.Empty
                        Year = 0
                        Duration = TimeSpan.Zero
                    ElseIf Data.SourceType = MediaSourceTypes.File Then
                        If IO.File.Exists(Data.Path) Then
                            Using f = TagLib.File.Create(Data.Path)
                                Artist = If(f.Tag.Performers.Length > 0, f.Tag.Performers(0), "")
                                Title = If(String.IsNullOrEmpty(f.Tag.Title),
                                   IO.Path.GetFileNameWithoutExtension(Data.Path),
                                   f.Tag.Title)
                                Album = f.Tag.Album
                                Genre = If(f.Tag.Genres.Length > 0, f.Tag.Genres(0), "")
                                Year = f.Tag.Year
                                Duration = f.Properties.Duration
                            End Using
                        Else
                            'Fallbacks if file is missing
                            Artist = String.Empty
                            Title = IO.Path.GetFileNameWithoutExtension(Data.Path)
                            Album = String.Empty
                            Genre = String.Empty
                            Year = 0
                            Duration = TimeSpan.Zero
                        End If
                    Else
                        'For other source types, we can't read metadata from a file, so we use the path as the title and leave other fields blank.
                        Artist = String.Empty
                        Title = Data.Path
                        Album = String.Empty
                        Genre = String.Empty
                        Year = 0
                        Duration = TimeSpan.Zero
                    End If
                Catch
                    'Graceful fallback if TagLib fails
                    Artist = String.Empty
                    Title = IO.Path.GetFileNameWithoutExtension(Data.Path)
                    Album = String.Empty
                    Genre = String.Empty
                    Year = 0
                    Duration = TimeSpan.Zero
                End Try
            End Sub

        End Class
        Public Class ListViewColumnInfo
            Public Property DisplayIndex As Integer
            Public Property Width As Integer

            Public Shared Function ToJson(list As List(Of ListViewColumnInfo)) As String
                Return JsonSerializer.Serialize(list)
            End Function
            Public Shared Function FromJson(json As String) As List(Of ListViewColumnInfo)
                If String.IsNullOrWhiteSpace(json) Then
                    Return New List(Of ListViewColumnInfo)
                End If

                Return JsonSerializer.Deserialize(Of List(Of ListViewColumnInfo))(json)
            End Function

        End Class
        Friend ExtensionDictionary As New Dictionary(Of String, String) 'ExtensionDictionary is a dictionary that maps file extensions to their respective media types.
        Friend AudioExtensionDictionary As New Dictionary(Of String, String) 'AudioExtensionDictionary is a dictionary that maps audio file extensions to their respective media types.
        Friend VideoExtensionDictionary As New Dictionary(Of String, String) 'ExtensionDictionary is a dictionary that maps file extensions to their respective media types.
        Private clickCount As Integer = 0
        Private WithEvents NIAppClickTimer As New System.Windows.Forms.Timer With {.Interval = SystemInformation.DoubleClickTime}
        Private WithEvents TimerHistoryAutoSave As New System.Windows.Forms.Timer 'HistoryAutoSaveTimer is a timer that automatically saves the history at regular intervals.
        Private WithEvents TimerHistoryUpdate As New System.Windows.Forms.Timer 'HistoryUpdate is a timer that allows for a delay in the updating of the Play Count.
        Private WithEvents TimerRandomHistoryUpdate As New System.Windows.Forms.Timer 'RandomHistoryUpdate is a timer that allows for a delay in the adding of a song to the random history.
        Private WithEvents TimerScreenSaverWatcher As New System.Windows.Forms.Timer 'ScreenSaverWatcher is a timer that checks the state of the screensaver, sets the ScreenSaverActive flag, and acts accordingly.
        Private ReadOnly Watchers As New List(Of System.IO.FileSystemWatcher) 'Watchers is a set of file system watchers that monitors changes in the library folders.
        Private WithEvents WatcherWorkTimer As New Timers.Timer(1000) 'WatcherWorkTimer is a timer that debounces file system watcher events to prevent multiple rapid events from being processed.
        Private ReadOnly WatcherWorkList As New Collections.Generic.List(Of String) 'WatcherWorkList is a list of files that have been changed, created, deleted, or renamed by the file system watchers.
        Private ScreenSaverActive As Boolean = False 'ScreenSaverActive is a flag that indicates whether the screensaver is currently active.
        Private ScreenLocked As Boolean = False 'ScreenLocked is a flag that indicates whether the screen is currently locked.
        Friend ReadOnly HistoryThisSessionStartTime As DateTime = DateTime.Now 'Records the time when the current session started.
        Friend ReadOnly AdjustScreenBoundsNormalWindow As Byte = 8 'AdjustScreenBoundsNormalWindow is the number of pixels to adjust the screen bounds for normal windows.
        Friend ReadOnly AdjustScreenBoundsDialogWindow As Byte = 10 'AdjustScreenBoundsDialogWindow is the number of pixels to adjust the screen bounds for dialog windows.
        Friend ReadOnly TrimEndSearch() As Char = {CChar(" "), CChar("("), CChar(")"), CChar("0"), CChar("1"), CChar("2"), CChar("3"), CChar("4"), CChar("5"), CChar("6"), CChar("7"), CChar("8"), CChar("9")} 'TrimEndSearch is a string used to trim whitespace characters from the end of strings.
        Friend ReadOnly AttributionSkye As String = "https://github.com/YodeSkye/SkyeMusic" ' AttributionSkye is the URL for the Skye Music project.
        Friend ReadOnly AttributionUpdate As String = "https://github.com/YodeSkye/SkyeMusic/releases/latest" ' AttributionUpdate is the URL for the latest release of Skye Music, where users can download updates and view change logs.
        Friend ReadOnly AttributionCompanion As String = "https://github.com/YodeSkye/SkyeMusicCompanion/releases" ' AttributionCompanion is the download URL for the Companion Client.
        Friend ReadOnly AttributionMicrosoft As String = "https://www.microsoft.com" 'AttributionMicrosoft is the URL for Microsoft, which provides various APIs and libraries used in the application.
        Friend ReadOnly AttributionVLC As String = "https://docs.videolan.me/libvlcsharp/" 'AttributionVLC is the URL for VLCSharp, which provides media playback capabilities in the application.
        Friend ReadOnly AttributionNAudio As String = "https://github.com/naudio/NAudio" 'AttributionNAudio is the URL for NAudio, which provides audio processing capabilities in the application.
        Friend ReadOnly AttributionSQLite As String = "https://www.sqlite.org/index.html" 'AttributionSQLite is the URL for SQLite, which provides database functionality in the application.
        Friend ReadOnly AttributionSyncFusion As String = "https://www.syncfusion.com/" 'AttributionSyncFusion is the URL for Syncfusion, which provides UI controls and libraries used in the application.
        Friend ReadOnly AttributionTagLibSharp As String = "https://github.com/mono/taglib-sharp" 'AttributionTagLibSharp is the URL for TagLib# library, which is used for reading and writing metadata in media files.
        Friend ReadOnly AttributionMusicBrainz As String = "https://musicbrainz.org/doc/MusicBrainz_API" 'AttributionMusicBrainz is the URL for MusicBrainz API, which provides music metadata services used in the application.
        Friend ReadOnly AttributionIcons8 As String = "https://icons8.com/" 'AttributionIcons8 is the URL for Icons8, which provides icons used in the application.
        Friend ReadOnly SponsorGitHub As String = "https://github.com/sponsors/YodeSkye" 'SponsorGitHub is the URL for the GitHub Sponsors page of the application's developer.
        Friend ReadOnly SponsorPayPal As String = "https://www.paypal.com/donate/?hosted_button_id=RVH5T9H69G6CS" 'SponsorPayPal is the URL for the PayPal donation page for the application's developer.
        Friend ReadOnly TipFont As New Font("Segoe UI", 12) 'Font for Tooltips
        Friend ReadOnly NowPlayingToastTitleFont As New Font("Segoe UI", 16)
        Friend ReadOnly NowPlayingToastMessageFont As New Font("Segoe UI", 16, FontStyle.Bold)
        Friend ReadOnly ToastTitleFont As New Font("Segoe UI", 12, FontStyle.Bold)
        Friend ReadOnly ToastMessageFont As New Font("Segoe UI", 12)
        Friend ReadOnly PlaylistRegularFont As New Font("Segoe UI", 12, FontStyle.Regular) 'Regular font for playlist titles
        Friend ReadOnly PlaylistBoldFont As New Font("Segoe UI", 12, FontStyle.Bold) 'Bold font for playlist titles
        Friend ReadOnly DummyMenu As New ContextMenuStrip()
        Friend ReadOnly Http As New HttpClient()
        Friend DirectoryLastSelectedSource As Integer = -1 'DirectoryLastSelectedSource stores the last selected source in the Directory form.
        Friend Property PlayerIsMiniMode As Boolean
        Friend ReadOnly Property IsVolumeBoostEnabled As Boolean
            Get
                Select Case Settings.AudioOutputModule
                    Case AudioOutputModuleTypes.DirectSound
                        Return True
                    Case AudioOutputModuleTypes.WASAPI
                        Return False
                    Case Else
                        Return False
                End Select
            End Get
        End Property

        ' Forms & Tray
        Friend FrmPlayer As Player 'FmrPlayer is the main player window that provides advanced playback controls and displays detailed information about the currently playing media.
        Friend FrmMiniPlayer As PlayerMini 'FrmMiniPlayer is the mini player window that provides basic playback controls.
        Friend FrmLibrary As Library 'FrmLibrary is the main library window that displays the media library.
        Friend FrmDirectory As Directory 'FrmDirectory is the internet radio directory window that allows users to browse and play internet radio stations.
        Friend FrmHistory As History 'FrmHistory is the history window that displays the playback history and statistics.
        Friend FrmOptions As Options 'FrmOptions is the options window that allows users to customize various settings of the application.
        Friend FrmTagEditor As TagEditor 'FrmTagEditor is the tag editor window that allows users to edit metadata tags of media files.
        Friend FrmLog As Log 'FrmLog is the log window that displays the application log.
        Friend FrmAbout As About 'FrmAbout is the about window that provides information about the application, its developers, and its open-source nature.
        Friend FrmChangeLog As ChangeLog 'FrmChangeLog is the change log window that displays a log of changes and updates made to the application across different versions.
        Friend FrmHelp As Help 'FrmHelp is the help window that provides user guides, FAQs, and support resources for the application.
        Friend FrmCompanionClients As CompanionClients 'FrmCompanionClients is the companion clients window that allows users to manage and monitor connected companion devices.
        Friend FrmDevTools As DevTools 'FrmDevTools is the developer tools window that provides debugging and database access features.
        Friend NIApp As New NotifyIcon 'NIApp is the system tray icon for the application.
        Private ReadOnly _activeDragFilters As New Dictionary(Of Form, FormDragFilter)()

        ' HotKeys, customizable hotkeys are in settings, but these are the default hotkeys for global media control.
        Friend Structure HotKey
            Public WinID As Integer
            Public Description As String
            Public Key As Keys
            Public KeyCode As Byte
            Public KeyMod As Byte
            ReadOnly Property KeyText As String
                Get
                    Dim parts As New List(Of String)()

                    If (Key And Keys.Control) = Keys.Control Then parts.Add("Ctrl")
                    If (Key And Keys.Shift) = Keys.Shift Then parts.Add("Shift")
                    If (Key And Keys.Alt) = Keys.Alt Then parts.Add("Alt")

                    ' Extract the base key code without the modifier flags
                    Dim baseKey As Keys = Key And Not Keys.Modifiers

                    ' Only add the base key if it's not one of the modifier keys themselves
                    If baseKey <> Keys.None AndAlso baseKey <> Keys.ControlKey AndAlso baseKey <> Keys.ShiftKey AndAlso baseKey <> Keys.Menu Then parts.Add(baseKey.ToString())

                    Return String.Join(" + ", parts)
                End Get
            End Property
            Sub New(id As Integer, description As String, key As Keys, keycode As Byte, keymod As Byte)
                Me.WinID = id
                Me.Description = description
                Me.Key = key
                Me.KeyCode = keycode
                Me.KeyMod = keymod
            End Sub
        End Structure
        Private ReadOnly HotKeys As New Collections.Generic.List(Of HotKey) 'HotKeys is a list of hotkeys used in the application for global media control.
        Private ReadOnly HotKeyPlay As New HotKey(0, "Global Play/Pause", Keys.MediaPlayPause, Skye.WinAPI.VK_MEDIA_PLAY_PAUSE, 0) 'HotKeyPlay is a hotkey for global play/pause functionality.
        Private ReadOnly HotKeyStop As New HotKey(1, "Global Stop", Keys.MediaStop, Skye.WinAPI.VK_MEDIA_STOP, 0) 'HotKeyStop is a hotkey for global stop functionality.
        Private ReadOnly HotKeyNext As New HotKey(2, "Global Next Track", Keys.MediaNextTrack, Skye.WinAPI.VK_MEDIA_NEXT_TRACK, 0) 'HotKeyNext is a hotkey for global next track functionality.
        Private ReadOnly HotKeyPrevious As New HotKey(3, "Global Previous Track", Keys.MediaPreviousTrack, Skye.WinAPI.VK_MEDIA_PREV_TRACK, 0) 'HotKeyPrevious is a hotkey for global previous track functionality.

        ' Paths
        Friend ReadOnly UserPath As String = Skye.Common.StorageManager.GetAppDirectory 'UserPath is the base path for user-specific files.
#If DEBUG Then
        Private ReadOnly RegPath As String = "Software\\" + My.Application.Info.ProductName + "DEV" 'RegPath is the path to the registry key where application settings are stored.
        Friend ReadOnly LibraryPath As String = UserPath + My.Application.Info.ProductName + "LibraryDEV.xml" 'LibraryPath is the path to the media library XML file.
        Private ReadOnly HistoryPath As String = UserPath + My.Application.Info.ProductName + "HistoryDEV.xml" 'HistoryPath is the path to the media history XML file.
        Private ReadOnly HistoryDatabasePath As String = UserPath + My.Application.Info.ProductName + "HistoryDEV.db" 'HistoryDatabasePath is the path to the SQLite database file.
        Friend ReadOnly DirectoryFavoritesPath As String = UserPath + My.Application.Info.ProductName + "DirectoryFavoritesDEV.json" 'DirectoryFavoritesPath is the path to the Directory Favorites JSON file.
        Friend ReadOnly DownloadPath As String = UserPath + "DownloadsDEV\" 'DownloadPath is the path to the Downloads folder.
#Else
        Private ReadOnly RegPath As String = "Software\\" + My.Application.Info.ProductName 'RegPath is the path to the registry key where application settings are stored.
        Friend ReadOnly LibraryPath As String = UserPath + My.Application.Info.ProductName + "Library.xml" 'LibraryPath is the path to the media library XML file.
        Private ReadOnly HistoryPath As String = UserPath + My.Application.Info.ProductName + "History.xml" 'HistoryPath is the path to the media history XML file.
        Private ReadOnly HistoryDatabasePath As String = UserPath + My.Application.Info.ProductName + "History.db" 'HistoryDatabasePath is the path to the SQLite database file.
        Friend ReadOnly DirectoryFavoritesPath As String = UserPath + My.Application.Info.ProductName + "DirectoryFavorites.json" 'DirectoryFavoritesPath is the path to the Directory Favorites JSON file.
        Friend ReadOnly DownloadPath As String = UserPath + "Downloads\" 'DownloadPath is the path to the Downloads folder.
#End If
        Public ReadOnly Property HistoryDBConnectionString As String
            Get
                Return $"Data Source={HistoryDatabasePath};Version=3;Synchronous=Normal;Busy Timeout=5000;"
            End Get
        End Property

        ' Themes
        Friend Enum Themes
            BlueAccent
            PinkAccent
            EmeraldAccent
            VioletAccent
            AmberAccent
            TealAccent
            HighContrast
            Light
            Dark
            DarkPink
            Blossom
            CrimsonEmber
            MidnightBlue
            ForestGreen
            SolarGold
            Amethyst
            Glacier
        End Enum
        Friend Structure ThemeProperties
            Public IsAccent As Boolean
            Public BackColor As Color
            Public TextColor As Color
            Public HoverColor As Color
            Public ControlBackColor As Color
            Public ButtonBackColor As Color
            Public ButtonTextColor As Color
            Public AccentTextColor As Color
            Public InactiveTitleBarColor As Color
            Public InactiveSearchTextColor As Color
            Public PlayerPlay As Image
            Public PlayerPause As Image
            Public PlayerStop As Image
            Public PlayerNext As Image
            Public PlayerPrevious As Image
            Public PlayerFastForward As Image
            Public PlayerFastReverse As Image
            Public BaseFont As Font
            Public SubBaseFont As Font
        End Structure
        Friend CurrentTheme As ThemeProperties 'Holds the current theme settings of the application.
        Friend Event ThemeChanged As EventHandler
        Friend Sub InvokeThemeChanged()
            RaiseEvent ThemeChanged(Nothing, EventArgs.Empty)
        End Sub
        Private ReadOnly BlueAccentTheme As New ThemeProperties With { 'Used by Splash Screen
            .IsAccent = True,
            .BackColor = Color.FromArgb(255, 35, 35, 35),
            .TextColor = Color.DodgerBlue,
            .HoverColor = Color.LightBlue,
            .ControlBackColor = Color.FromArgb(255, 35, 35, 35),
            .ButtonBackColor = Color.SlateGray,
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerAccentPlay,
            .PlayerPause = Resources.ImagePlayerAccentPause,
            .PlayerStop = Resources.ImagePlayerAccentStop,
            .PlayerNext = Resources.ImagePlayerAccentNext,
            .PlayerPrevious = Resources.ImagePlayerAccentPrevious,
            .PlayerFastForward = Resources.ImagePlayerAccentFastForward,
            .PlayerFastReverse = Resources.ImagePlayerAccentFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F, FontStyle.Regular, GraphicsUnit.Point),
            .SubBaseFont = New Font("Segoe UI", 11.0F, FontStyle.Regular, GraphicsUnit.Point)}
        Private ReadOnly PinkAccentTheme As New ThemeProperties With {
            .IsAccent = True,
            .BackColor = Color.FromArgb(255, 35, 35, 35),
            .TextColor = Color.DeepPink,
            .HoverColor = Color.HotPink,
            .ControlBackColor = Color.FromArgb(255, 35, 35, 35),
            .ButtonBackColor = Color.DeepPink,
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F, FontStyle.Regular, GraphicsUnit.Point),
            .SubBaseFont = New Font("Segoe UI", 11.0F, FontStyle.Regular, GraphicsUnit.Point)}
        Private ReadOnly EmeraldAccentTheme As New ThemeProperties With {
            .IsAccent = True,
            .BackColor = Color.FromArgb(255, 35, 35, 35),
            .TextColor = Color.MediumSpringGreen,
            .HoverColor = Color.FromArgb(255, 80, 255, 180),
            .ControlBackColor = Color.FromArgb(255, 35, 35, 35),
            .ButtonBackColor = Color.FromArgb(255, 0, 180, 120),
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F),
            .SubBaseFont = New Font("Segoe UI", 11.0F)
        }
        Private ReadOnly VioletAccentTheme As New ThemeProperties With {
            .IsAccent = True,
            .BackColor = Color.FromArgb(255, 35, 35, 35),
            .TextColor = Color.MediumOrchid,
            .HoverColor = Color.Plum,
            .ControlBackColor = Color.FromArgb(255, 35, 35, 35),
            .ButtonBackColor = Color.MediumOrchid,
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F),
            .SubBaseFont = New Font("Segoe UI", 11.0F)
        }
        Private ReadOnly AmberAccentTheme As New ThemeProperties With {
            .IsAccent = True,
            .BackColor = Color.FromArgb(255, 35, 35, 35),
            .TextColor = Color.Gold,
            .HoverColor = Color.FromArgb(255, 255, 215, 100),
            .ControlBackColor = Color.FromArgb(255, 35, 35, 35),
            .ButtonBackColor = Color.FromArgb(255, 255, 170, 0),
            .ButtonTextColor = Color.Black,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerBlackPlay,
            .PlayerPause = Resources.ImagePlayerBlackPause,
            .PlayerStop = Resources.ImagePlayerBlackStop,
            .PlayerNext = Resources.ImagePlayerBlackNext,
            .PlayerPrevious = Resources.ImagePlayerBlackPrevious,
            .PlayerFastForward = Resources.ImagePlayerBlackFastForward,
            .PlayerFastReverse = Resources.ImagePlayerBlackFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F),
            .SubBaseFont = New Font("Segoe UI", 11.0F)
        }
        Private ReadOnly TealAccentTheme As New ThemeProperties With {
            .IsAccent = True,
            .BackColor = Color.FromArgb(255, 35, 35, 35),
            .TextColor = Color.MediumTurquoise,
            .HoverColor = Color.FromArgb(255, 120, 240, 220),
            .ControlBackColor = Color.FromArgb(255, 35, 35, 35),
            .ButtonBackColor = Color.FromArgb(255, 0, 160, 160),
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F),
            .SubBaseFont = New Font("Segoe UI", 11.0F)
        }
        Private ReadOnly HighContrastTheme As New ThemeProperties With {
            .IsAccent = False,
            .BackColor = Color.Black,
            .TextColor = Color.White,
            .HoverColor = Color.FromArgb(255, 40, 40, 40),
            .ControlBackColor = Color.Black,
            .ButtonBackColor = Color.FromArgb(255, 255, 0, 0),
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = Color.Gray,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F),
            .SubBaseFont = New Font("Segoe UI", 11.0F)
        }
        Private ReadOnly LightTheme As New ThemeProperties With {
            .IsAccent = False,
            .BackColor = Color.FromArgb(255, 241, 240, 240), 'SystemColors.Control = 240,240,240, set to avoid transparency issues in ToolTipEX
            .TextColor = Color.Black,
            .HoverColor = SystemColors.Window,
            .ControlBackColor = SystemColors.Window,
            .ButtonBackColor = SystemColors.Window,
            .ButtonTextColor = Color.Black,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerBlackPlay,
            .PlayerPause = Resources.ImagePlayerBlackPause,
            .PlayerStop = Resources.ImagePlayerBlackStop,
            .PlayerNext = Resources.ImagePlayerBlackNext,
            .PlayerPrevious = Resources.ImagePlayerBlackPrevious,
            .PlayerFastForward = Resources.ImagePlayerBlackFastForward,
            .PlayerFastReverse = Resources.ImagePlayerBlackFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F, FontStyle.Regular, GraphicsUnit.Point),
            .SubBaseFont = New Font("Segoe UI", 11.0F, FontStyle.Regular, GraphicsUnit.Point)}
        Private ReadOnly DarkTheme As New ThemeProperties With {
            .IsAccent = False,
            .BackColor = Color.FromArgb(255, 35, 35, 35),
            .TextColor = Color.White,
            .HoverColor = Color.LightSlateGray,
            .ControlBackColor = Color.FromArgb(255, 35, 35, 35),
            .ButtonBackColor = Color.SlateGray,
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F, FontStyle.Regular, GraphicsUnit.Point),
            .SubBaseFont = New Font("Segoe UI", 11.0F, FontStyle.Regular, GraphicsUnit.Point)}
        Private ReadOnly DarkPinkTheme As New ThemeProperties With {
            .IsAccent = False,
            .BackColor = Color.FromArgb(255, 35, 35, 35),
            .TextColor = Color.DeepPink,
            .HoverColor = Color.LightSlateGray,
            .ControlBackColor = Color.FromArgb(255, 35, 35, 35),
            .ButtonBackColor = Color.SlateGray,
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F, FontStyle.Regular, GraphicsUnit.Point),
            .SubBaseFont = New Font("Segoe UI", 11.0F, FontStyle.Regular, GraphicsUnit.Point)}
        Private ReadOnly BlossomTheme As New ThemeProperties With {
            .IsAccent = False,
            .BackColor = Color.Pink,
            .TextColor = Color.DeepPink,
            .HoverColor = Color.HotPink,
            .ControlBackColor = Color.Pink,
            .ButtonBackColor = Color.HotPink,
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = Color.Gray,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F, FontStyle.Regular, GraphicsUnit.Point),
            .SubBaseFont = New Font("Segoe UI", 11.0F, FontStyle.Regular, GraphicsUnit.Point)}
        Friend ReadOnly CrimsonEmberTheme As New ThemeProperties With { 'Used by Splash Screen
            .IsAccent = False,
            .BackColor = Color.FromArgb(255, 128, 13, 13),
            .TextColor = Color.AntiqueWhite,
            .HoverColor = Color.IndianRed,
            .ControlBackColor = Color.IndianRed,
            .ButtonBackColor = Color.FromArgb(255, 200, 20, 20),
            .ButtonTextColor = Color.AntiqueWhite,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = Color.Gray,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F, FontStyle.Regular, GraphicsUnit.Point),
            .SubBaseFont = New Font("Segoe UI", 11.0F, FontStyle.Regular, GraphicsUnit.Point)}
        Private ReadOnly MidnightBlueTheme As New ThemeProperties With {
            .IsAccent = False,
            .BackColor = Color.FromArgb(255, 20, 24, 33),
            .TextColor = Color.FromArgb(220, 230, 245),
            .HoverColor = Color.FromArgb(255, 35, 45, 60),
            .ControlBackColor = Color.FromArgb(255, 20, 24, 33),
            .ButtonBackColor = Color.FromArgb(255, 45, 55, 75),
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F),
            .SubBaseFont = New Font("Segoe UI", 11.0F)
        }
        Private ReadOnly ForestGreenTheme As New ThemeProperties With {
            .IsAccent = False,
            .BackColor = Color.FromArgb(255, 28, 38, 32),
            .TextColor = Color.FromArgb(200, 240, 220),
            .HoverColor = Color.FromArgb(255, 40, 55, 48),
            .ControlBackColor = Color.FromArgb(255, 28, 38, 32),
            .ButtonBackColor = Color.FromArgb(255, 50, 80, 65),
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F),
            .SubBaseFont = New Font("Segoe UI", 11.0F)
        }
        Private ReadOnly SolarGoldTheme As New ThemeProperties With {
            .IsAccent = False,
            .BackColor = Color.FromArgb(255, 250, 247, 235),
            .TextColor = Color.FromArgb(60, 50, 30),
            .HoverColor = Color.FromArgb(255, 255, 252, 240),
            .ControlBackColor = Color.FromArgb(255, 255, 252, 240),
            .ButtonBackColor = Color.FromArgb(255, 230, 200, 80),
            .ButtonTextColor = Color.Black,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = Color.Gray,
            .PlayerPlay = Resources.ImagePlayerBlackPlay,
            .PlayerPause = Resources.ImagePlayerBlackPause,
            .PlayerStop = Resources.ImagePlayerBlackStop,
            .PlayerNext = Resources.ImagePlayerBlackNext,
            .PlayerPrevious = Resources.ImagePlayerBlackPrevious,
            .PlayerFastForward = Resources.ImagePlayerBlackFastForward,
            .PlayerFastReverse = Resources.ImagePlayerBlackFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F),
            .SubBaseFont = New Font("Segoe UI", 11.0F)
        }
        Private ReadOnly AmethystTheme As New ThemeProperties With {
            .IsAccent = False,
            .BackColor = Color.FromArgb(255, 32, 24, 45),
            .TextColor = Color.FromArgb(220, 200, 255),
            .HoverColor = Color.FromArgb(255, 50, 40, 70),
            .ControlBackColor = Color.FromArgb(255, 32, 24, 45),
            .ButtonBackColor = Color.FromArgb(255, 70, 50, 110),
            .ButtonTextColor = Color.White,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = SystemColors.InactiveCaption,
            .PlayerPlay = Resources.ImagePlayerWhitePlay,
            .PlayerPause = Resources.ImagePlayerWhitePause,
            .PlayerStop = Resources.ImagePlayerWhiteStop,
            .PlayerNext = Resources.ImagePlayerWhiteNext,
            .PlayerPrevious = Resources.ImagePlayerWhitePrevious,
            .PlayerFastForward = Resources.ImagePlayerWhiteFastForward,
            .PlayerFastReverse = Resources.ImagePlayerWhiteFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F),
            .SubBaseFont = New Font("Segoe UI", 11.0F)
        }
        Private ReadOnly GlacierTheme As New ThemeProperties With {
            .IsAccent = False,
            .BackColor = Color.FromArgb(255, 235, 245, 255),
            .TextColor = Color.FromArgb(30, 50, 70),
            .HoverColor = Color.FromArgb(255, 245, 250, 255),
            .ControlBackColor = Color.FromArgb(255, 245, 250, 255),
            .ButtonBackColor = Color.FromArgb(255, 200, 220, 240),
            .ButtonTextColor = Color.Black,
            .AccentTextColor = Color.White,
            .InactiveTitleBarColor = Color.FromArgb(255, 243, 243, 243),
            .InactiveSearchTextColor = Color.Gray,
            .PlayerPlay = Resources.ImagePlayerBlackPlay,
            .PlayerPause = Resources.ImagePlayerBlackPause,
            .PlayerStop = Resources.ImagePlayerBlackStop,
            .PlayerNext = Resources.ImagePlayerBlackNext,
            .PlayerPrevious = Resources.ImagePlayerBlackPrevious,
            .PlayerFastForward = Resources.ImagePlayerBlackFastForward,
            .PlayerFastReverse = Resources.ImagePlayerBlackFastReverse,
            .BaseFont = New Font("Segoe UI", 12.0F),
            .SubBaseFont = New Font("Segoe UI", 11.0F)
        }

        ' Database
        Friend Class PlayData
            Public Property Path As String ' Path is the file path of the song or stream that is currently being played.
            Public Property StartPlayTime As DateTime ' StartPlayTime is the timestamp when the playback of the song or stream started.
            Public Property IsValid As Boolean = False ' IsValid indicates whether the song is found in the history db.
            Public Property StopPlayTime As DateTime ' StopPlayTime is the timestamp when the playback of the song or stream stopped.
            Public Property PlayTrigger As PlayTriggers ' PlayTrigger indicates what triggered the playback of the song or stream.
        End Class
        Friend SongPlayData As New PlayData
        Friend Class PlayRecord
            Public Property ID As Integer
            Public Property Path As String
            Public Property StartPlayTime As DateTime
            Public Property StopPlayTime As DateTime
            Public Property Duration As Integer
            Public Property PlayTrigger As String
        End Class
        Private ReadOnly ScrobbleHttpClient As New HttpClient() With {.Timeout = TimeSpan.FromSeconds(10)}
        Private _lbNowPlayingCts As Threading.CancellationTokenSource
        Private ReadOnly _lbNowPlayingLock As New Object()
        Private _lbNowPlayingActive As Boolean = False

        ' XML Saved History
        Friend History As New Collections.Generic.List(Of Song) 'History is a list that stores the history of songs and streams in the Library and Playlist.
        Friend HistoryTotalPlayedSongs As UInteger = 0 'Tracks the total number of songs played since the history was first created.
        Private HistoryChanged As Boolean = False 'Tracks if history has been changed.
        <Serializable>
        Public Class HistoryData
            Public Property SchemaVersion As Integer = 2
            Public Property History As List(Of Song)
            Public Property TotalPlayedSongs As UInteger
        End Class

        ' Visualizers
        Friend Enum CircularSpectrumWeightingModes
            Balanced
            BassHeavy
            TrebleBright
            Raw
            Warm
            VShape
            MidFocus
        End Enum
        Friend Enum ClassicSpectrumAnalyzerBandMappingModes
            Linear
            Logarithmic
        End Enum
        Friend Enum FractalCloudPalettes
            Normal
            Firestorm
            Aurora
            CosmicRainbow
        End Enum
        Friend Enum OscilloscopeChannelModes
            Mono
            StereoLeft
            StereoRight
            StereoBoth
        End Enum
        Friend Enum ParticleNebulaPalettePresets
            Cosmic
            Firestorm
            Oceanic
            Aurora
            MonochromeGlow
        End Enum
        Friend Structure ParticleNebulaPalette ' Structure to hold colors
            Public BassColor As Color
            Public MidColor As Color
            Public TrebleColor As Color
        End Structure
        Friend Function ParticleNebulaGetPalette(preset As ParticleNebulaPalettePresets) As ParticleNebulaPalette ' Helper to get palette colors from preset
            Select Case preset
                Case ParticleNebulaPalettePresets.Cosmic
                    Return New ParticleNebulaPalette With {
                            .BassColor = Color.FromArgb(180, 200, 50, 200),
                            .MidColor = Color.FromArgb(180, 50, 200, 255),
                            .TrebleColor = Color.FromArgb(200, 255, 255, 180)}
                Case ParticleNebulaPalettePresets.Firestorm
                    Return New ParticleNebulaPalette With {
                            .BassColor = Color.DarkRed,
                            .MidColor = Color.Orange,
                            .TrebleColor = Color.White}
                Case ParticleNebulaPalettePresets.Oceanic
                    Return New ParticleNebulaPalette With {
                            .BassColor = Color.Navy,
                            .MidColor = Color.Teal,
                            .TrebleColor = Color.Aqua}
                Case ParticleNebulaPalettePresets.Aurora
                    Return New ParticleNebulaPalette With {
                            .BassColor = Color.Green,
                            .MidColor = Color.Magenta,
                            .TrebleColor = Color.Violet}
                Case ParticleNebulaPalettePresets.MonochromeGlow
                    Return New ParticleNebulaPalette With {
                            .BassColor = Color.DarkGray,
                            .MidColor = Color.Silver,
                            .TrebleColor = Color.White}
                Case Else
                    Return New ParticleNebulaPalette With {
                            .BassColor = Color.Gray,
                            .MidColor = Color.LightGray,
                            .TrebleColor = Color.White}
            End Select
        End Function
        Friend ParticleNebulaActivePalette As ParticleNebulaPalette = ParticleNebulaGetPalette(ParticleNebulaPalettePresets.Cosmic)

        ' Volume Monitor
        Private _volCts As CancellationTokenSource
        Private _volTimer As PeriodicTimer
        Private _lastVol As Integer = -1
        Private _lastMute As Boolean = False
        Private _audioEndpoint As MMDevice
        Friend ReadOnly Property CurrentVolumePercent As Integer
            Get
                If _audioEndpoint Is Nothing Then Return 0
                Try
                    Dim scalar = _audioEndpoint.AudioEndpointVolume.MasterVolumeLevelScalar
                    Return CInt(Math.Round(scalar * 100))
                Catch
                    Return 0
                End Try
            End Get
        End Property
        Friend ReadOnly Property CurrentMute As Boolean
            Get
                If _audioEndpoint Is Nothing Then Return False
                Try
                    Return _audioEndpoint.AudioEndpointVolume.Mute
                Catch
                    Return False
                End Try
            End Get
        End Property
        Friend Event SystemVolumeChanged(newVolume As Integer)
        Friend Event SystemMuteChanged(isMuted As Boolean)

        ' Companion Server
        Friend Class CompanionPlaylistItem
            Public Property Title As String
            Public Property Path As String
        End Class
        Friend Property CompanionServerRunning As Boolean = False 'CompanionServerRunning is a flag that indicates whether the companion server is currently running.
        Friend _playlistJson As String = "[]"
        Friend Class CompanionControlServerClass

            Private ReadOnly _player As Player
            Private _listener As TcpListener
            Private _running As Boolean = False
            Private ReadOnly _clients As New List(Of CompanionClientInfo)
            Private ReadOnly _clientLock As New Object()
            Friend ReadOnly Property ClientCount As Integer
                Get
                    SyncLock _clientLock
                        Return _clients.Count
                    End SyncLock
                End Get
            End Property

            Friend Sub New(player As Player)
                _player = player
            End Sub

            Friend Function Start(port As Integer) As Boolean
                If _running Then Return True
                _player.BuildPlaylistJson() ' Ensure playlist JSON is built before accepting any client connections that might request it.

                Try
                    _listener = New TcpListener(IPAddress.Any, port)
                    _listener.Start()
                    _running = True
                    Task.Run(AddressOf ListenLoop)
                    Return True
                Catch ex As SocketException When ex.SocketErrorCode = SocketError.AddressAlreadyInUse
                    Skye.Common.Log.Write("Companion Server Failed to Start: Port " & port & " already in use.")
                    _running = False
                    Return False
                Catch ex As Exception
                    Skye.Common.Log.Write("Companion Server Failed to Start: " & ex.Message)
                    _running = False
                    Return False
                End Try

            End Function
            Friend Sub [Stop]()
                If Not _running Then Exit Sub

                _running = False
                Try
                    _listener.Stop()
                Catch
                End Try

                Broadcast("serverclosing")
                System.Threading.Thread.Sleep(100)

                ' Close all clients
                SyncLock _clientLock
                    For Each info In _clients
                        Try : info.Client.Close() : Catch : End Try
                    Next
                    _clients.Clear()
                End SyncLock

            End Sub
            Private Async Function ListenLoop() As Task
                While _running
                    Try
                        Dim client = Await _listener.AcceptTcpClientAsync()
                        AddClient(client)
                        Dim info As CompanionClientInfo
                        SyncLock _clientLock
                            info = _clients.Last()
                        End SyncLock
                        HandleClient(info)
                    Catch ex As Exception
                        If Not _running Then Exit While
                        If ex.Message.Contains("The I/O operation has been aborted") Then Continue While ' Normal shutdown exception thrown when TcpListener.Stop() aborts the pending Accept call. This is expected behavior and not an error, so we ignore it.
                        Skye.Common.Log.Write("Companion Server Listener Error: " & ex.Message)
                    End Try
                End While
            End Function
            Private Sub AddClient(client As TcpClient)
                SyncLock _clientLock
                    _clients.Add(New CompanionClientInfo With {.Client = client})
                End SyncLock
            End Sub
            Private Sub RemoveClient(client As TcpClient)
                SyncLock _clientLock
                    Dim info = _clients.FirstOrDefault(Function(x) x.Client Is client)
                    If info IsNot Nothing Then _clients.Remove(info)
                End SyncLock
                Try : client.Close() : Catch : End Try
            End Sub
            Private Sub HandleClient(info As CompanionClientInfo)
                Task.Run(Async Function()
                             Using info.Client
                                 Try
                                     Dim stream = info.Client.GetStream()
                                     Dim reader As New StreamReader(stream)

                                     While _running AndAlso info.Client.Connected
                                         Dim cmd = Await reader.ReadLineAsync()

                                         If cmd Is Nothing Then Exit While

                                         info.LastMessageAt = DateTime.Now

                                         ProcessCommand(info, cmd)
                                     End While
                                 Catch
                                     ' Client died — normal
                                 End Try
                                 RemoveClient(info.Client)
                             End Using
                         End Function)
            End Sub
            Private Sub ProcessCommand(info As CompanionClientInfo, cmd As String)
                Dim parts = cmd.Split("|"c, 2)
                Dim command = parts(0).ToUpperInvariant()
                Dim payload As String = If(parts.Length > 1, parts(1), String.Empty)

                Debug.WriteLine($"[CLIENT] IP={info.IP}, Name={info.Name}, ConnectedAt={info.ConnectedAt}, LastMessageAt={info.LastMessageAt}, Cmd={cmd}")

                Select Case command
                    Case "NOWPLAYING"
                        BroadcastNowPlaying()
                        Return
                    Case "HELLO"
                        info.Name = payload
                        Return
                    Case "VOL"
                        ' Client wants current system volume (0–100)
                        'Skye.Common.Log.Write($"Companion Client '{info.Name}' requested current volume level. ({cmd})")
                        Try
                            Broadcast($"vol|{CurrentVolumePercent}")
                        Catch
                            ' ignore or log if endpoint is unavailable
                        End Try
                        Return
                    Case "MUTE"
                        ' Client wants current system mute state (true/false)
                        'Skye.Common.Log.Write($"Companion Client '{info.Name}' requested current mute setting. ({cmd})")
                        Try
                            Broadcast($"mute|{CurrentMute}")
                        Catch
                            ' ignore or log if endpoint is unavailable
                        End Try
                        Return
                    Case "VOLSET"
                        ' Client is setting system volume (0–100)
                        'Skye.Common.Log.Write($"Companion Client '{info.Name}' requested to set volume to {payload}. ({cmd})")
                        Dim newVol As Integer
                        If Integer.TryParse(payload, newVol) Then
                            SetSystemVolume(newVol)
                        End If
                        Return
                    Case "MUTESET"
                        ' Client is setting mute state (true/false)
                        'Skye.Common.Log.Write($"Companion Client '{info.Name}' requested to set mute state to {payload}. ({cmd})")
                        Dim newMute As Boolean
                        If Boolean.TryParse(payload, newMute) Then
                            SetSystemMute(newMute)
                        End If
                        Return
                    Case "PLAYLIST"
                        SendToClient(info, "PLAYLIST|" & _playlistJson)
                    Case String.Empty
                        Return
                    Case Else
                        _player.BeginInvoke(Sub()
                                                Select Case command
                                                    Case "PLAY", "PAUSE", "TOGGLE"
                                                        _player.TogglePlay()
                                                    Case "STOP"
                                                        _player.UserStopPlay()
                                                    Case "SEEK"
                                                        HandleSeek(payload)
                                                    Case "NEXT"
                                                        _player.PlayNext()
                                                    Case "PREVIOUS"
                                                        _player.PlayPrevious()
                                                    Case "PLAYPATH"
                                                        _player.PlayFromCompanion(payload)
                                                    Case "QUEUEPATH"
                                                        _player.QueuePath(payload)
                                                End Select
                                            End Sub)

                End Select
            End Sub
            Friend Sub Broadcast(message As String)
                SyncLock _clientLock
                    For Each info In _clients.ToList()
                        Try
                            Dim writer As New StreamWriter(info.Client.GetStream()) With {.AutoFlush = True}
                            writer.WriteLine(message)
                            Debug.WriteLine("Sent to Companion Client: " & message)
                        Catch
                            _clients.Remove(info)
                        End Try
                    Next
                End SyncLock
            End Sub
            Friend Sub SendToClient(info As CompanionClientInfo, message As String)
                Try
                    Dim writer As New StreamWriter(info.Client.GetStream()) With {.AutoFlush = True}
                    writer.WriteLine(message)
                    Debug.WriteLine("Sent to Companion Client " & info.Name & ": " & message)
                Catch
                    ' Remove dead client
                    SyncLock _clientLock
                        _clients.Remove(info)
                    End SyncLock
                End Try
            End Sub
            Friend Function GetClients() As List(Of CompanionClientInfo)
                SyncLock _clientLock
                    ' Return a shallow copy so UI can't modify the real list
                    Return _clients.ToList()
                End SyncLock
            End Function
            Friend Sub DisconnectClient(info As CompanionClientInfo)
                If info Is Nothing Then Exit Sub
                RemoveClient(info.Client)
            End Sub
            Private Sub HandleSeek(payload As String)
                Dim newPos As Integer
                If Not Integer.TryParse(payload, newPos) Then Exit Sub

                ' Get duration from the media player (seconds)
                Dim durationSec As Integer = CInt(_player.GetDurationSeconds)

                ' If duration is 0 (streams), just ignore seek
                If durationSec <= 0 Then Exit Sub

                ' Clamp
                If newPos < 0 Then newPos = 0
                If newPos > durationSec Then newPos = durationSec

                ' Seek by setting Position (seconds)
                _player.SeekToSecondsFromCompanion(newPos)

                ' Broadcast updated NOWPLAYING snapshot
                BroadcastNowPlaying()
            End Sub

        End Class
        Friend Class CompanionClientInfo
            Public Property Client As TcpClient
            Public Property Name As String = "< Unknown >"
            Public Property ConnectedAt As DateTime = DateTime.Now
            Public Property LastMessageAt As DateTime = DateTime.Now
            Public ReadOnly Property IP As String
                Get
                    Try
                        Return CType(Client.Client.RemoteEndPoint, IPEndPoint).Address.ToString()
                    Catch
                        Return String.Empty
                    End Try
                End Get
            End Property
        End Class
        Friend CompanionControlServer As CompanionControlServerClass

        ' Speech Recognition
        Friend VoiceEngine As VoiceController ' VoiceEngine is the main controller for voice recognition and command processing.
        Friend VoicePhraseToKeyMap As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) ' VoicePhraseToKeyMap maps recognized voice phrases to corresponding key(path) commands for playback control.
        Private _voicePushToTalkActive As Boolean = False
        Friend Property VoicePushToTalkActive As Boolean ' VoicePushToTalkActive indicates whether the push-to-talk feature is currently active (i.e., the user has pressed the push-to-talk key).
            Get
                Return _voicePushToTalkActive
            End Get
            Set(ByVal value As Boolean)
                ' Only run side-effects if the value is actually changing
                If _voicePushToTalkActive <> value Then
                    _voicePushToTalkActive = value
                    OnVoicePushToTalkActiveChanged(_voicePushToTalkActive)
                End If
            End Set
        End Property
        Private Const VOICEPTT_DUCK_VOLUME_TARGET As Integer = 20 ' Target volume level (0-100) when push-to-talk is active
        Private VoiceOriginalVolume As Integer = -1 ' Stores the original system volume as a percent before push-to-talk is activated
        Friend VoiceAudioIsDucked As Boolean = False ' Flag indicating whether the audio has been ducked for push-to-talk
        Private WithEvents VoicePushToTalkTimer As New System.Windows.Forms.Timer() With {.Interval = 6500}

        ' Settings
        Friend Class Settings

            ' App
            Friend Shared SuspendOnSessionChange As Boolean = True 'Flag that indicates whether the application should suspend playback and minimize when the session changes (e.g., screen saver starts, screen locks).
            Friend Shared SaveWindowMetrics As Boolean = False 'Flag that indicates whether to save and restore window positions and sizes.
            Friend Shared Theme As Themes = Themes.CrimsonEmber 'The current theme of the application.
            Friend Shared DirectoryLocation As New Point(-AdjustScreenBoundsNormalWindow - 1, -1)
            Friend Shared DirectorySize As New Size(-1, -1)
            Friend Shared LogLocation As New Point(-AdjustScreenBoundsNormalWindow - 1, -1)
            Friend Shared LogSize As New Size(-1, -1)
            Friend Shared HelperApp1Name As String = String.Empty
            Friend Shared HelperApp1Path As String = String.Empty
            Friend Shared HelperApp2Name As String = String.Empty
            Friend Shared HelperApp2Path As String = String.Empty
            Friend Shared ChangeLogLastVersionShown As String = String.Empty
            Friend Shared ShowTrayIcon As Boolean = False
            Friend Shared MinimizeToTray As Boolean = False
            Friend Shared LastUpdateCheck As DateTime = DateTime.MinValue
            Friend Shared LatestKnownVersion As String = String.Empty
            Friend Shared EnableCompanionServer As Boolean = False
            Friend Shared CompanionServerPort As Integer = 5050
            Friend Shared EnableAudioStreaming As Boolean = False
            Friend Shared AudioStreamingPort As Integer = 5051
            Friend Shared AudioStreamingBitrate As AudioStreamBitrate = AudioStreamBitrate.Medium
            Friend Shared EnableVoiceCommands As Boolean = False
            Friend Shared VoicePushToTalk As Boolean = True

            ' Player
            Friend Shared AudioOutputModule As AudioOutputModuleTypes = AudioOutputModuleTypes.DirectSound
            Friend Shared PlayerLocation As New Point(-AdjustScreenBoundsNormalWindow - 1, -1)
            Friend Shared PlayerSize As New Size(-1, -1)
            Friend Shared PlayerMiniLocation As New Point(-AdjustScreenBoundsNormalWindow - 1, -1)
            Friend Shared PlayerPositionShowElapsed As Boolean = True
            Friend Shared PlayerMetersShowHorizontal As Boolean = True
            Friend Shared PlayerMetersShowVertical As Boolean = False
            Friend Shared PlayMode As PlayModes = PlayModes.Random
            Friend Shared ShowNowPlayingToast As Boolean = True
            Friend Shared NowPlayingToastLocation As Skye.UI.ToastLocation = Skye.UI.ToastLocation.TopRight
            Friend Shared ScrobbleEnabled As Boolean = False
            Friend Shared ScrobbleListenBrainzEnabled As Boolean = False
            Friend Shared ScrobbleListenBrainzNowPlaying As Boolean = False
            Friend Shared ScrobbleListenBrainzToken As String = String.Empty

            ' Playlist
            Friend Shared Playlists As Collections.Generic.List(Of String)
            Friend Shared PlaylistTitleFormat As PlaylistTitleFormats = PlaylistTitleFormats.ArtistSong
            Friend Shared PlaylistTitleRemoveSpaces As Boolean = False
            Friend Shared PlaylistTitleSeparator As String = " "
            Friend Shared PlaylistVideoIdentifier As String = String.Empty
            Friend Shared PlaylistDefaultAction As PlaylistActions = PlaylistActions.Play
            Friend Shared PlaylistSearchAction As PlaylistActions = PlaylistActions.Play
            Friend Shared PlaylistStatusMessageDisplayTime As Byte = 8 '0 - 60, 0 = Don't display status messages.
            Friend Shared PlaylistColumns As New List(Of ListViewColumnInfo)
            'Friend Shared PlaylistSortColumn As Integer = -1 '-1 = No sort ' Deprecated
            'Friend Shared PlaylistSortOrder As SortOrder = SortOrder.None ' Deprecated
            Friend Shared PlaylistSorts As New Dictionary(Of String, (Integer, SortOrder))(StringComparer.OrdinalIgnoreCase)
            Friend Shared LibraryColumns As New List(Of ListViewColumnInfo)
            Friend Shared LibrarySortColumn As Integer = -1 '-1 = No sort
            Friend Shared LibrarySortOrder As SortOrder = SortOrder.None

            ' Library
            Friend Shared LibraryLocation As New Point(-AdjustScreenBoundsNormalWindow - 1, -1)
            Friend Shared LibrarySize As New Size(-1, -1)
            Friend Shared LibrarySearchFolders As New Collections.Generic.List(Of String)
            Friend Shared LibrarySearchSubFolders As Boolean = True
            Friend Shared WatcherEnabled As Boolean = False 'Flag that indicates whether to watch for changes in the library folders.
            Friend Shared WatcherUpdateLibrary As Boolean = False 'Flag that indicates whether to automatically update the library when changes are detected in the file system.
            Friend Shared WatcherUpdatePlaylist As Boolean = False 'Flag that indicates whether to automatically update the playlist when changes are detected in the file system.

            ' History
            Friend Shared HistoryLocation As New Point(-AdjustScreenBoundsNormalWindow - 1, -1)
            Friend Shared HistorySize As New Size(-1, -1)
            Friend Shared RandomHistoryUpdateInterval As Byte = 5 '0-60 'Interval in seconds to add the currently playing song to the shuffle play history.
            Friend Shared HistoryUpdateInterval As Byte = 5 '0-60 'Interval in seconds to update the play count of the currently playing song.
            Friend Shared HistoryAutoSaveInterval As UShort = 5 '1-1440 'Interval in minutes to automatically save the history.
            Friend Shared HistoryViewMaxRecords As UShort = 25 'Maximum number of records to display in the history view.

            ' Customizable HotKeys
            Friend Shared HotKeyVoicePushToTalk As HotKey 'HotKeyPushToTalk is a hotkey for global voice command push-to-talk functionality.

            ' Visualizers
            Friend Shared Visualizer As String = "Rainbow Bar" 'The current visualizer used in the application.
            Friend Shared VisualizerMiniMode As Boolean = False 'Whether the mini mode is enabled for the visualizer. (Used in MiniPlayer)
            Friend Shared Visualizers As New Settings.VisualizerSettings
            Friend Class VisualizerSettings

                ' Rainbow Bar Visualizer Settings
                Public Property RainbowBarAllowMiniMode As Boolean = True 'Whether to allow mini mode for the rainbow bar visualizer.
                Public Property RainbowBarCount As Integer = 32 '8-128 'Number of bars to display.
                Public Property RainbowBarGain As Single = 100.0F '10F-1000F 'Controls bar height sensitivity. Higher gain exaggerates quiet sounds, lower gain keeps bars smaller.
                Public Property RainbowBarShowPeaks As Boolean = True 'Whether to show peak indicators.
                Public Property RainbowBarPeakDecaySpeed As Integer = 7 '1-20 'Peak falloff per frame
                Public Property RainbowBarPeakThickness As Integer = 6 '1-20 'Width of peak indicators
                Public Property RainbowBarPeakThreshold As Integer = 50 '0-200 'Pixels above bottom 'Threshold to avoid flicker at bottom
                Public Property RainbowBarPeakHoldFrames As Integer = 10 '0-60 How long peaks “stick” before decaying. At 30 FPS, 30 = ~1 second.
                Public Property RainbowBarHueCycleSpeed As Single = 2.0F '0.1F-20F 'How fast rainbow shifts

                ' Classic Spectrum Analyzer
                Public Property ClassicSpectrumAnalyzerAllowMiniMode As Boolean = True 'Whether to allow mini mode for the classic spectrum analyzer.
                Public Property ClassicSpectrumAnalyzerBarCount As Integer = 64 ' 16-96
                Public Property ClassicSpectrumAnalyzerGain As Single = 3.2F ' 1.0F-9.9F Gain multiplier for audio data.
                Public Property ClassicSpectrumAnalyzerSmoothing As Single = 0.7F ' 0.0 - 0.95F Weight for previous frame vs new frame. 0 = instant response, 0.95 = very sluggish.
                Public Property ClassicSpectrumAnalyzerShowPeaks As Boolean = True
                Public Property ClassicSpectrumAnalyzerPeakDecay As Integer = 2 ' 1-10 px per frame
                Public Property ClassicSpectrumAnalyzerPeakHoldFrames As Integer = 10 '0-60 How long peaks “stick” before decaying. At 30 FPS, 30 = ~1 second.
                Public Property ClassicSpectrumAnalyzerBandMappingMode As ClassicSpectrumAnalyzerBandMappingModes = ClassicSpectrumAnalyzerBandMappingModes.Linear

                ' Circular Spectrum Visualizer Settings
                Public Property CircularSpectrumAllowMiniMode As Boolean = True 'Whether to allow mini mode for the circular spectrum visualizer.
                Public Property CircularSpectrumWeightingMode As CircularSpectrumWeightingModes = CircularSpectrumWeightingModes.Raw ' Frequency emphasis curve
                Public Property CircularSpectrumGain As Single = 6.0F ' 1.0F - 30.0F *10 Gain Factor for magnitudes
                Public Property CircularSpectrumSmoothing As Single = 0.3F ' 0.0F - 1.0F *100 Blend Factor for smoothing (0 = no smoothing, 1 = max smoothing)
                Public Property CircularSpectrumLineWidth As Integer = 1 ' 1 - 5 Thickness of each spoke line
                Public Property CircularSpectrumRadiusFactor As Single = 0.3F ' 0.1F - 0.5F *10 ' Proportion of control size used as base radius
                Public Property CircularSpectrumFill As Boolean = False ' Whether to fill the area under the spectrum

                ' Waveform Visualizer Settings
                Public Property WaveformAllowMiniMode As Boolean = True ' Whether to allow mini mode for the waveform visualizer.
                Public Property WaveformFill As Boolean = False ' Whether to fill underneath the waveform.

                ' Oscilloscope Visualizer Settings
                Public Property OscilloscopeAllowMiniMode As Boolean = True ' Whether to allow mini mode for the oscilloscope visualizer.
                Public Property OscilloscopeChannelMode As OscilloscopeChannelModes = OscilloscopeChannelModes.Mono ' Channel mode for the oscilloscope.
                Public Property OscilloscopeGain As Single = 1.0F ' 0.1F - 8.0F *10 Gain multiplier for the oscilloscope data.
                Public Property OscilloscopeSmoothing As Single = 0.3F ' 0.0F - 1.0F *100 Smoothing factor for the oscilloscope data. 0 = no smoothing, 1 = maximum smoothing.
                Public Property OscilloscopeLineWidth As Single = 1.5F ' 0.5F - 10.0F *10 Width of the oscilloscope line.
                Public Property OscilloscopeEnableGlow As Boolean = False ' Whether to enable glow effect on the oscilloscope line.
                Public Property OscilloscopeFadeAlpha As Integer = 48 ' 16 - 128 Alpha value for the glow effect. Higher values = less after glow.

                ' Fractal Cloud Visualizer Settings
                Public Property FractalCloudAllowMiniMode As Boolean = True ' Whether to allow mini mode for the fractal cloud visualizer.
                Public Property FractalCloudPalette As FractalCloudPalettes = FractalCloudPalettes.Normal 'The color palette used for the fractal cloud visualizer.
                Public Property FractalCloudSwirlSpeedBase As Double = 0.01F ' 0.001F-0.050F Base speed of swirl rotation.
                Public Property FractalCloudSwirlSpeedAudioFactor As Double = 10.0F ' 1-30 How much audio affects swirl speed.
                Public Property FractalCloudTimeIncrement As Double = 0.02F ' 0.005F-0.100F Increment for fractal time variable. Animation Speed.

                ' Hyperspace Tunnel Visualizer Settings
                Public Property HyperspaceTunnelAllowMiniMode As Boolean = True ' Whether to allow mini mode for the hyperspace tunnel visualizer.
                Public Property HyperspaceTunnelParticleCount As Integer = 1000 '100-5000 Number of particles in the tunnel.
                Public Property HyperspaceTunnelSwirlSpeedBase As Double = 0.05F ' 0.01F-0.20F Base speed of swirl rotation.
                Public Property HyperspaceTunnelSwirlSpeedAudioFactor As Double = 0.2F ' 0.05F-1.00F How much audio affects swirl speed.
                Public Property HyperspaceTunnelParticleSpeedBase As Double = 2.0F ' 1.0F-5.0F Base speed of particles coming at you.
                Public Property HyperspaceTunnelParticleSpeedAudioFactor As Double = 20.0F ' 5-50 How much audio affects particle speed.

                ' Star Field Visualizer Settings
                Public Property StarFieldAllowMiniMode As Boolean = True ' Whether to allow mini mode for the star field visualizer.
                Public Property StarFieldStarCount As Integer = 750 ' 100-2000 Number of stars in the field.
                Public Property StarFieldBaseSpeed As Single = 2.0F ' 1.0F-5.0F Minimum star movement speed.
                Public Property StarFieldAudioSpeedFactor As Integer = 10 ' 0-100 How much audio level boosts star speed.
                Public Property StarFieldMaxStarSize As Integer = 6 ' 2-12 Maximum size of stars.

                'Particle Nebula Visualizer Settings
                Public Property ParticleNebulaAllowMiniMode As Boolean = True ' Whether to allow mini mode for the particle nebula visualizer.
                Public Property ParticleNebulaSpawnMultiplier As Single = 2.0F ' 0.5 – 10.0 *10 ' Nebula Density. Higher = More Particles.
                Public Property ParticleNebulaVelocityScale As Integer = 50 ' 10 - 200 *1 ' Speed of Particle Movement.
                Public Property ParticleNebulaSizeScale As Integer = 20 ' 5 – 50 *1 ' Size of Particles. Higher = Bigger Particles.
                Public Property ParticleNebulaFadeRate As Single = 0.005F '0.001 – 0.02 *10000 ' How Quickly Particles Fade Out.
                Public Property ParticleNebulaSwirlStrength As Single = 0.15F ' 0.0 – 0.5 *100 ' How Strongly Particles Swirl.
                Public Property ParticleNebulaSwirlBias As Single = 0.0F '-1 - 1 0-2*100-1 ' Directional Bias. -1 = mostly CCW, 0 = Balanced, +1 = mostly CW
                Public Property ParticleNebulaActivePalettePreset As ParticleNebulaPalettePresets = ParticleNebulaPalettePresets.Cosmic ' Selected Color Palette.
                Public Property ParticleNebulaRainbowColors As Boolean = False ' Use Rainbow Coloring Instead of Palette.
                Public Property ParticleNebulaShowTrails As Boolean = False ' Whether to Draw Particle Trails.
                Public Property ParticleNebulaFadeTrails As Boolean = False ' Whether Trail Segments Fade Out.
                Public Property ParticleNebulaTrailAlpha As Single = 0.5F ' 0.1 – 1.0 *100 ' Brightness of Trail Segments.
                Public Property ParticleNebulaShowBloom As Boolean = False ' Whether to Draw Bloom Effect.
                Public Property ParticleNebulaBloomIntensity As Single = 0.5F ' 0.1 – 2.0 *10 ' Bloom Brightness Multiplier.
                Public Property ParticleNebulaBloomRadius As Integer = 2 ' 1 – 5 *1 ' How Many Extra Bloom Rings to Draw.
                Public Property ParticleNebulaHighFrequencyBoost As Single = 1.0F ' 0.5 - 3.0 *10 ' Boost for High Frequency Bands, which can be overpowered by bass. Higher values increase the influence of highs on particle behavior and color.
            End Class

            Friend Shared Sub Load()
                Try
                    Dim starttime As TimeSpan = My.Computer.Clock.LocalTime.TimeOfDay
                    Dim RegKey As Microsoft.Win32.RegistryKey = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RegPath)
                    Dim RegSubKey As Microsoft.Win32.RegistryKey

                    ' General App Settings
                    Try : Settings.Theme = CType([Enum].Parse(GetType(App.Themes), RegKey.GetValue("Theme", App.Themes.CrimsonEmber.ToString).ToString), App.Themes)
                    Catch : Settings.Theme = App.Themes.CrimsonEmber
                    End Try
                    Select Case RegKey.GetValue("ShowTrayIcon", "False").ToString
                        Case "True", "1" : Settings.ShowTrayIcon = True
                        Case Else : Settings.ShowTrayIcon = False
                    End Select
                    Select Case RegKey.GetValue("MinimizeToTray", "False").ToString
                        Case "True", "1" : Settings.MinimizeToTray = True
                        Case Else : Settings.MinimizeToTray = False
                    End Select
                    Select Case RegKey.GetValue("SuspendOnSessionChange", "True").ToString
                        Case "False", "0" : Settings.SuspendOnSessionChange = False
                        Case Else : Settings.SuspendOnSessionChange = True
                    End Select
                    Select Case RegKey.GetValue("SaveWindowMetrics", "False").ToString
                        Case "True", "1" : Settings.SaveWindowMetrics = True
                        Case Else : Settings.SaveWindowMetrics = False
                    End Select
                    DirectoryLocation.X = Skye.Common.RegistryHelper.GetInt("DirectoryLocationX", -AdjustScreenBoundsNormalWindow - 1)
                    DirectoryLocation.Y = Skye.Common.RegistryHelper.GetInt("DirectoryLocationY", -1)
                    DirectorySize.Width = Skye.Common.RegistryHelper.GetInt("DirectorySizeX", -1)
                    DirectorySize.Height = Skye.Common.RegistryHelper.GetInt("DirectorySizeY", -1)
                    Settings.LogLocation.X = CInt(Val(RegKey.GetValue("LogLocationX", (-AdjustScreenBoundsNormalWindow - 1).ToString)))
                    Settings.LogLocation.Y = CInt(Val(RegKey.GetValue("LogLocationY", (-1).ToString)))
                    Settings.LogSize.Width = CInt(Val(RegKey.GetValue("LogSizeX", (-1).ToString)))
                    Settings.LogSize.Height = CInt(Val(RegKey.GetValue("LogSizeY", (-1).ToString)))
                    Settings.HelperApp1Name = RegKey.GetValue("HelperApp1Name", String.Empty).ToString
                    Settings.HelperApp1Path = RegKey.GetValue("HelperApp1Path", String.Empty).ToString
                    Settings.HelperApp2Name = RegKey.GetValue("HelperApp2Name", String.Empty).ToString
                    Settings.HelperApp2Path = RegKey.GetValue("HelperApp2Path", String.Empty).ToString
                    Settings.ChangeLogLastVersionShown = RegKey.GetValue("ChangeLogLastVersionShown", String.Empty).ToString
                    Dim dt As DateTime
                    If DateTime.TryParse(CStr(RegKey.GetValue("LastUpdateCheck", String.Empty)), dt) Then
                        Settings.LastUpdateCheck = dt
                    Else
                        Settings.LastUpdateCheck = DateTime.MinValue
                    End If
                    Settings.LatestKnownVersion = RegKey.GetValue("LatestKnownVersion", String.Empty).ToString
                    Settings.EnableCompanionServer = Skye.Common.RegistryHelper.GetBool("EnableCompanionServer", False)
                    Settings.CompanionServerPort = Skye.Common.RegistryHelper.GetInt("CompanionServerPort", 5050)
                    Settings.EnableAudioStreaming = Skye.Common.RegistryHelper.GetBool("EnableAudioStreaming", False)
                    Settings.AudioStreamingPort = Skye.Common.RegistryHelper.GetInt("AudioStreamingPort", 5051)
                    Dim savedBitrateValue As Integer = Skye.Common.RegistryHelper.GetInt("AudioStreamingBitrate", CInt(AudioStreamBitrate.Medium))
                    Settings.AudioStreamingBitrate = CType(savedBitrateValue, AudioStreamBitrate)
                    Settings.EnableVoiceCommands = Skye.Common.RegistryHelper.GetBool("EnableVoiceCommands", False)
                    Settings.VoicePushToTalk = Skye.Common.RegistryHelper.GetBool("VoicePushToTalk", True)

                    ' Player Settings
                    Settings.AudioOutputModule = CType(Skye.Common.RegistryHelper.GetInt("AudioOutputModule", AudioOutputModuleTypes.DirectSound), AudioOutputModuleTypes)
                    Settings.PlayerLocation.X = CInt(Val(RegKey.GetValue("PlayerLocationX", (-AdjustScreenBoundsNormalWindow - 1).ToString)))
                    Settings.PlayerLocation.Y = CInt(Val(RegKey.GetValue("PlayerLocationY", (-1).ToString)))
                    Settings.PlayerSize.Width = CInt(Val(RegKey.GetValue("PlayerSizeX", (-1).ToString)))
                    Settings.PlayerSize.Height = CInt(Val(RegKey.GetValue("PlayerSizeY", (-1).ToString)))
                    PlayerMiniLocation.X = Skye.Common.RegistryHelper.GetInt("PlayerMiniLocationX", -AdjustScreenBoundsNormalWindow - 1)
                    PlayerMiniLocation.Y = Skye.Common.RegistryHelper.GetInt("PlayerMiniLocationY", -1)
                    Select Case RegKey.GetValue("PlayerPositionShowElapsed", "True").ToString
                        Case "False", "0" : PlayerPositionShowElapsed = False
                        Case Else : PlayerPositionShowElapsed = True
                    End Select
                    Settings.PlayerMetersShowHorizontal = Skye.Common.RegistryHelper.GetBool("PlayerMetersShowHorizontal", True)
                    Settings.PlayerMetersShowVertical = Skye.Common.RegistryHelper.GetBool("PlayerMetersShowVertical", False)
                    Try : Settings.PlayMode = CType([Enum].Parse(GetType(App.PlayModes), RegKey.GetValue("PlayMode", App.PlayModes.Random.ToString).ToString), PlayModes)
                    Catch : Settings.PlayMode = App.PlayModes.Random
                    End Try
                    Select Case RegKey.GetValue("ShowNowPlayingToast", "True").ToString
                        Case "False", "0" : Settings.ShowNowPlayingToast = False
                        Case Else : Settings.ShowNowPlayingToast = True
                    End Select
                    Try : Settings.NowPlayingToastLocation = CType([Enum].Parse(GetType(Skye.UI.ToastLocation), RegKey.GetValue("NowPlayingToastLocation", Skye.UI.ToastLocation.TopRight.ToString).ToString), Skye.UI.ToastLocation)
                    Catch : Settings.NowPlayingToastLocation = Skye.UI.ToastLocation.TopRight
                    End Try
                    Settings.ScrobbleEnabled = Skye.Common.RegistryHelper.GetBool("ScrobbleEnabled", False)
                    Settings.ScrobbleListenBrainzEnabled = Skye.Common.RegistryHelper.GetBool("ScrobbleListenBrainzEnabled", False)
                    Settings.ScrobbleListenBrainzNowPlaying = Skye.Common.RegistryHelper.GetBool("ScrobbleListenBrainzNowPlaying", False)
                    Settings.ScrobbleListenBrainzToken = Skye.Common.RegistryHelper.GetString("ScrobbleListenBrainzToken", String.Empty)

                    ' Playlist Settings
                    LoadPlaylists()
                    LoadSortStates()
                    Try : Settings.PlaylistTitleFormat = CType([Enum].Parse(GetType(App.PlaylistTitleFormats), RegKey.GetValue("PlaylistTitleFormat", App.PlaylistTitleFormats.ArtistSong.ToString).ToString), PlaylistTitleFormats)
                    Catch : Settings.PlaylistTitleFormat = App.PlaylistTitleFormats.ArtistSong
                    End Try
                    Select Case RegKey.GetValue("PlaylistTitleRemoveSpaces", "False").ToString
                        Case "True", "1" : Settings.PlaylistTitleRemoveSpaces = True
                        Case Else : Settings.PlaylistTitleRemoveSpaces = False
                    End Select
                    Settings.PlaylistTitleSeparator = RegKey.GetValue("PlaylistTitleSeparator", " ").ToString
                    Settings.PlaylistVideoIdentifier = RegKey.GetValue("PlaylistVideoIdentifier", String.Empty).ToString
                    Try : Settings.PlaylistDefaultAction = CType([Enum].Parse(GetType(App.PlaylistActions), RegKey.GetValue("PlaylistDefaultAction", App.PlaylistActions.Play.ToString).ToString), App.PlaylistActions)
                    Catch : Settings.PlaylistDefaultAction = App.PlaylistActions.Play
                    End Try
                    Try : Settings.PlaylistSearchAction = CType([Enum].Parse(GetType(App.PlaylistActions), RegKey.GetValue("PlaylistSearchAction", App.PlaylistActions.Play.ToString).ToString), App.PlaylistActions)
                    Catch : Settings.PlaylistSearchAction = App.PlaylistActions.Play
                    End Try
                    Settings.PlaylistStatusMessageDisplayTime = CByte(Val(RegKey.GetValue("PlaylistStatusMessageDisplayTime", 8.ToString)))
                    If Settings.PlaylistStatusMessageDisplayTime > 60 Then
                        Settings.PlaylistStatusMessageDisplayTime = 60 'Limit the value to a maximum of 60 seconds
                    End If
                    Dim json As String = Skye.Common.RegistryHelper.GetString("PlaylistColumns", "")
                    App.Settings.PlaylistColumns = ListViewColumnInfo.FromJson(json)
                    json = Skye.Common.RegistryHelper.GetString("LibraryColumns", "")
                    App.Settings.LibraryColumns = ListViewColumnInfo.FromJson(json)
                    Settings.LibrarySortColumn = Skye.Common.RegistryHelper.GetInt("LibrarySortColumn", -1)
                    Dim sortOrderString = Skye.Common.RegistryHelper.GetString("LibrarySortOrder", "None")
                    Try
                        Settings.LibrarySortOrder = CType([Enum].Parse(GetType(SortOrder), sortOrderString), SortOrder)
                    Catch
                        Settings.LibrarySortOrder = SortOrder.None
                    End Try

                    ' Library Settings
                    Settings.LibraryLocation.X = CInt(Val(RegKey.GetValue("LibraryLocationX", (-AdjustScreenBoundsNormalWindow - 1).ToString)))
                    Settings.LibraryLocation.Y = CInt(Val(RegKey.GetValue("LibraryLocationY", (-1).ToString)))
                    Settings.LibrarySize.Width = CInt(Val(RegKey.GetValue("LibrarySizeX", (-1).ToString)))
                    Settings.LibrarySize.Height = CInt(Val(RegKey.GetValue("LibrarySizeY", (-1).ToString)))
                    LibrarySearchFolders.Clear()
                    Select Case RegKey.GetValue("LibrarySearchSubFolders", "True").ToString
                        Case "False", "0" : LibrarySearchSubFolders = False
                        Case Else : LibrarySearchSubFolders = True
                    End Select
                    Select Case RegKey.GetValue("WatcherEnabled", "False").ToString
                        Case "True", "1" : WatcherEnabled = True
                        Case Else : WatcherEnabled = False
                    End Select
                    Select Case RegKey.GetValue("WatcherUpdateLibrary", "False").ToString
                        Case "True", "1" : WatcherUpdateLibrary = True
                        Case Else : WatcherUpdateLibrary = False
                    End Select
                    Select Case RegKey.GetValue("WatcherUpdatePlaylist", "False").ToString
                        Case "True", "1" : WatcherUpdatePlaylist = True
                        Case Else : WatcherUpdatePlaylist = False
                    End Select
                    RegSubKey = RegKey.CreateSubKey("LibraryWatchFolders")
                    For Each s As String In RegSubKey.GetValueNames : LibrarySearchFolders.Add(RegSubKey.GetValue(s).ToString) : Next
                    RegSubKey.Close()

                    ' History Settings
                    Settings.HistoryLocation.X = CInt(Val(RegKey.GetValue("HistoryLocationX", (-AdjustScreenBoundsNormalWindow - 1).ToString)))
                    Settings.HistoryLocation.Y = CInt(Val(RegKey.GetValue("HistoryLocationY", (-1).ToString)))
                    Settings.HistorySize.Width = CInt(Val(RegKey.GetValue("HistorySizeX", (-1).ToString)))
                    Settings.HistorySize.Height = CInt(Val(RegKey.GetValue("HistorySizeY", (-1).ToString)))
                    RandomHistoryUpdateInterval = CByte(Val(RegKey.GetValue("RandomHistoryUpdateInterval", 5.ToString)))
                    If RandomHistoryUpdateInterval > 60 Then
                        RandomHistoryUpdateInterval = 60 'Limit the interval to a maximum of 60 seconds
                    End If
                    HistoryUpdateInterval = CByte(Val(RegKey.GetValue("HistoryUpdateInterval", 5.ToString)))
                    If HistoryUpdateInterval > 60 Then
                        HistoryUpdateInterval = 60 'Limit the interval to a maximum of 60 seconds
                    End If
                    HistoryAutoSaveInterval = CUShort(Val(RegKey.GetValue("HistoryAutoSaveInterval", 5.ToString)))
                    If HistoryAutoSaveInterval < 1 Then
                        Settings.HistoryAutoSaveInterval = 1
                    ElseIf HistoryAutoSaveInterval > 1440 Then
                        HistoryAutoSaveInterval = 1440 'Limit the interval to a maximum of 1440 minutes (24 hours)
                    End If
                    HistoryViewMaxRecords = CUShort(Val(RegKey.GetValue("HistoryViewMaxRecords", 25.ToString)))

                    'HotKeys
                    Dim rawKey As Integer = RegistryHelper.GetInt("HotKeyVoicePushToTalkKey", CInt(Keys.V Or Keys.Control Or Keys.Shift))
                    Dim hotKey As Keys = If(rawKey >= 0, CType(rawKey, Keys), Keys.V Or Keys.Control Or Keys.Shift)
                    Dim rawcode As Integer = RegistryHelper.GetInt("HotKeyVoicePushToTalkKeyCode", CInt(Keys.V))
                    Dim hotKeyCode As Byte = CByte(Math.Clamp(rawcode, Byte.MinValue, Byte.MaxValue))
                    Dim rawMod As Integer = RegistryHelper.GetInt("HotKeyVoicePushToTalkKeyMod", Skye.WinAPI.MOD_CONTROL Or Skye.WinAPI.MOD_SHIFT)
                    Dim hotKeyMod As Byte = CByte(Math.Clamp(rawMod, Byte.MinValue, Byte.MaxValue))
                    HotKeyVoicePushToTalk = New HotKey(4, "Global Voice Command Push-To-Talk", hotKey, hotKeyCode, hotKeyMod)

                    ' Visualizer Settings
                    Visualizer = RegKey.GetValue("Visualizer", "Rainbow Bar").ToString ' Verified in Player.Load()
                    RegSubKey = RegKey.CreateSubKey("Visualizers")
                    Select Case RegSubKey.GetValue("RainbowBarAllowMiniMode", "True").ToString
                        Case "False", "0" : Visualizers.RainbowBarAllowMiniMode = False
                        Case Else : Visualizers.RainbowBarAllowMiniMode = True
                    End Select
                    Visualizers.RainbowBarCount = CInt(Val(RegSubKey.GetValue("RainbowBarCount", 32.ToString)))
                    Visualizers.RainbowBarGain = CSng(Val(RegSubKey.GetValue("RainbowBarGain", 100.0F.ToString)))
                    Select Case RegSubKey.GetValue("RainbowBarShowPeaks", "True").ToString
                        Case "False", "0" : Visualizers.RainbowBarShowPeaks = False
                        Case Else : Visualizers.RainbowBarShowPeaks = True
                    End Select
                    Visualizers.RainbowBarPeakDecaySpeed = CInt(Val(RegSubKey.GetValue("RainbowBarPeakDecaySpeed", 7.ToString)))
                    Visualizers.RainbowBarPeakThickness = CInt(Val(RegSubKey.GetValue("RainbowBarPeakThickness", 6.ToString)))
                    Visualizers.RainbowBarPeakThreshold = CInt(Val(RegSubKey.GetValue("RainbowBarPeakThreshold", 50.ToString)))
                    Visualizers.RainbowBarHueCycleSpeed = CSng(Val(RegSubKey.GetValue("RainbowBarHueCycleSpeed", 2.0F.ToString)))
                    Select Case RegSubKey.GetValue("ClassicSpectrumAnalyzerAllowMiniMode", "True").ToString
                        Case "False", "0" : Visualizers.ClassicSpectrumAnalyzerAllowMiniMode = False
                        Case Else : Visualizers.ClassicSpectrumAnalyzerAllowMiniMode = True
                    End Select
                    Visualizers.ClassicSpectrumAnalyzerBarCount = CInt(Val(RegSubKey.GetValue("ClassicSpectrumAnalyzerBarCount", 64.ToString)))
                    Visualizers.ClassicSpectrumAnalyzerGain = CSng(Val(RegSubKey.GetValue("ClassicSpectrumAnalyzerGain", 3.2F.ToString)))
                    Visualizers.ClassicSpectrumAnalyzerSmoothing = CSng(Val(RegSubKey.GetValue("ClassicSpectrumAnalyzerSmoothing", 0.7F.ToString)))
                    Select Case RegSubKey.GetValue("ClassicSpectrumAnalyzerShowPeaks", "True").ToString
                        Case "False", "0" : Visualizers.ClassicSpectrumAnalyzerShowPeaks = False
                        Case Else : Visualizers.ClassicSpectrumAnalyzerShowPeaks = True
                    End Select
                    Visualizers.ClassicSpectrumAnalyzerPeakDecay = CInt(Val(RegSubKey.GetValue("ClassicSpectrumAnalyzerPeakDecay", 2.ToString)))
                    Visualizers.ClassicSpectrumAnalyzerPeakHoldFrames = CInt(Val(RegSubKey.GetValue("ClassicSpectrumAnalyzerPeakHoldFrames", 10.ToString)))
                    Try : Visualizers.ClassicSpectrumAnalyzerBandMappingMode = CType([Enum].Parse(GetType(ClassicSpectrumAnalyzerBandMappingModes), RegSubKey.GetValue("ClassicSpectrumAnalyzerBandMappingMode", ClassicSpectrumAnalyzerBandMappingModes.Linear.ToString).ToString), ClassicSpectrumAnalyzerBandMappingModes)
                    Catch : Settings.Visualizers.ClassicSpectrumAnalyzerBandMappingMode = ClassicSpectrumAnalyzerBandMappingModes.Linear
                    End Try
                    Select Case RegSubKey.GetValue("CircularSpectrumAllowMiniMode", "True").ToString
                        Case "False", "0" : Visualizers.CircularSpectrumAllowMiniMode = False
                        Case Else : Visualizers.CircularSpectrumAllowMiniMode = True
                    End Select
                    Try : Visualizers.CircularSpectrumWeightingMode = CType([Enum].Parse(GetType(CircularSpectrumWeightingModes), RegSubKey.GetValue("CircularSpectrumWeightingMode", CircularSpectrumWeightingModes.Raw.ToString).ToString), CircularSpectrumWeightingModes)
                    Catch : Settings.Visualizers.CircularSpectrumWeightingMode = CircularSpectrumWeightingModes.Raw
                    End Try
                    Visualizers.CircularSpectrumGain = CSng(Val(RegSubKey.GetValue("CircularSpectrumGain", 6.0F.ToString)))
                    Visualizers.CircularSpectrumSmoothing = CSng(Val(RegSubKey.GetValue("CircularSpectrumSmoothing", 0.3F.ToString)))
                    Visualizers.CircularSpectrumLineWidth = CInt(Val(RegSubKey.GetValue("CircularSpectrumLineWidth", 1.ToString)))
                    Visualizers.CircularSpectrumRadiusFactor = CSng(Val(RegSubKey.GetValue("CircularSpectrumRadiusFactor", 0.3F.ToString)))
                    Select Case RegSubKey.GetValue("CircularSpectrumFill", "False").ToString
                        Case "True", "1" : Visualizers.CircularSpectrumFill = True
                        Case Else : Visualizers.CircularSpectrumFill = False
                    End Select
                    Select Case RegSubKey.GetValue("WaveformAllowMiniMode", "True").ToString
                        Case "False", "0" : Visualizers.WaveformAllowMiniMode = False
                        Case Else : Visualizers.WaveformAllowMiniMode = True
                    End Select
                    Select Case RegSubKey.GetValue("WaveformFill", "False").ToString
                        Case "True", "1" : Visualizers.WaveformFill = True
                        Case Else : Visualizers.WaveformFill = False
                    End Select
                    Select Case RegSubKey.GetValue("OscilloscopeAllowMiniMode", "True").ToString
                        Case "False", "0" : Visualizers.OscilloscopeAllowMiniMode = False
                        Case Else : Visualizers.OscilloscopeAllowMiniMode = True
                    End Select
                    Try : Visualizers.OscilloscopeChannelMode = CType([Enum].Parse(GetType(OscilloscopeChannelModes), RegSubKey.GetValue("OscilloscopeChannelMode", OscilloscopeChannelModes.Mono.ToString).ToString), OscilloscopeChannelModes)
                    Catch : Settings.Visualizers.OscilloscopeChannelMode = OscilloscopeChannelModes.Mono
                    End Try
                    Visualizers.OscilloscopeGain = CSng(Val(RegSubKey.GetValue("OscilloscopeGain", 1.0F.ToString)))
                    Visualizers.OscilloscopeSmoothing = CSng(Val(RegSubKey.GetValue("OscilloscopeSmoothing", 0.3F.ToString)))
                    Visualizers.OscilloscopeLineWidth = CSng(Val(RegSubKey.GetValue("OscilloscopeLineWidth", 1.5F.ToString)))
                    Select Case RegSubKey.GetValue("OscilloscopeEnableGlow", "False").ToString
                        Case "True", "1" : Visualizers.OscilloscopeEnableGlow = True
                        Case Else : Visualizers.OscilloscopeEnableGlow = False
                    End Select
                    Visualizers.OscilloscopeFadeAlpha = CInt(Val(RegSubKey.GetValue("OscilloscopeFadeAlpha", 48.ToString)))
                    Select Case RegSubKey.GetValue("FractalCloudAllowMiniMode", "True").ToString
                        Case "False", "0" : Visualizers.FractalCloudAllowMiniMode = False
                        Case Else : Visualizers.FractalCloudAllowMiniMode = True
                    End Select
                    Try : Visualizers.FractalCloudPalette = CType([Enum].Parse(GetType(FractalCloudPalettes), RegSubKey.GetValue("FractalCloudPalette", FractalCloudPalettes.Normal.ToString).ToString), FractalCloudPalettes)
                    Catch : Settings.Visualizers.FractalCloudPalette = FractalCloudPalettes.Normal
                    End Try
                    Visualizers.FractalCloudSwirlSpeedBase = CDbl(Val(RegSubKey.GetValue("FractalCloudSwirlSpeedBase", 0.01F.ToString)))
                    Visualizers.FractalCloudSwirlSpeedAudioFactor = CDbl(Val(RegSubKey.GetValue("FractalCloudSwirlSpeedAudioFactor", 10.0F.ToString)))
                    Visualizers.FractalCloudTimeIncrement = CDbl(Val(RegSubKey.GetValue("FractalCloudTimeIncrement", 0.02F.ToString)))
                    Select Case RegSubKey.GetValue("HyperspaceTunnelAllowMiniMode", "True").ToString
                        Case "False", "0" : Visualizers.HyperspaceTunnelAllowMiniMode = False
                        Case Else : Visualizers.HyperspaceTunnelAllowMiniMode = True
                    End Select
                    Visualizers.HyperspaceTunnelParticleCount = CInt(Val(RegSubKey.GetValue("HyperspaceTunnelParticleCount", 1000.ToString)))
                    Visualizers.HyperspaceTunnelSwirlSpeedBase = CDbl(Val(RegSubKey.GetValue("HyperspaceTunnelSwirlSpeedBase", 0.05F.ToString)))
                    Visualizers.HyperspaceTunnelSwirlSpeedAudioFactor = CDbl(Val(RegSubKey.GetValue("HyperspaceTunnelSwirlSpeedAudioFactor", 0.2F.ToString)))
                    Visualizers.HyperspaceTunnelParticleSpeedBase = CDbl(Val(RegSubKey.GetValue("HyperspaceTunnelParticleSpeedBase", 2.0F.ToString)))
                    Visualizers.HyperspaceTunnelParticleSpeedAudioFactor = CDbl(Val(RegSubKey.GetValue("HyperspaceTunnelParticleSpeedAudioFactor", 20.0F.ToString)))
                    Select Case RegSubKey.GetValue("StarFieldAllowMiniMode", "True").ToString
                        Case "False", "0" : Visualizers.StarFieldAllowMiniMode = False
                        Case Else : Visualizers.StarFieldAllowMiniMode = True
                    End Select
                    Visualizers.StarFieldStarCount = CInt(Val(RegSubKey.GetValue("StarFieldStarCount", 750.ToString)))
                    Visualizers.StarFieldBaseSpeed = CSng(Val(RegSubKey.GetValue("StarFieldBaseSpeed", 2.0F.ToString)))
                    Visualizers.StarFieldAudioSpeedFactor = CInt(Val(RegSubKey.GetValue("StarFieldAudioSpeedFactor", 10.ToString)))
                    Visualizers.StarFieldMaxStarSize = CInt(Val(RegSubKey.GetValue("StarFieldMaxStarSize", 6.ToString)))
                    Select Case RegSubKey.GetValue("ParticleNebulaAllowMiniMode", "True").ToString
                        Case "False", "0" : Visualizers.ParticleNebulaAllowMiniMode = False
                        Case Else : Visualizers.ParticleNebulaAllowMiniMode = True
                    End Select
                    Try : Visualizers.ParticleNebulaActivePalettePreset = CType([Enum].Parse(GetType(ParticleNebulaPalettePresets), RegSubKey.GetValue("ParticleNebulaActivePalettePreset", ParticleNebulaPalettePresets.Cosmic.ToString).ToString), ParticleNebulaPalettePresets)
                    Catch : Settings.Visualizers.ParticleNebulaActivePalettePreset = ParticleNebulaPalettePresets.Cosmic
                    End Try
                    Visualizers.ParticleNebulaBloomIntensity = CSng(Val(RegSubKey.GetValue("ParticleNebulaBloomIntensity", 0.5F.ToString)))
                    Visualizers.ParticleNebulaBloomRadius = CInt(Val(RegSubKey.GetValue("ParticleNebulaBloomRadius", 2.ToString)))
                    Visualizers.ParticleNebulaFadeRate = CSng(Val(RegSubKey.GetValue("ParticleNebulaFadeRate", 0.005F.ToString)))
                    Select Case RegSubKey.GetValue("ParticleNebulaFadeTrails", "False").ToString
                        Case "True", "1" : Visualizers.ParticleNebulaFadeTrails = True
                        Case Else : Visualizers.ParticleNebulaFadeTrails = False
                    End Select
                    Select Case RegSubKey.GetValue("ParticleNebulaRainbowColors", "False").ToString
                        Case "True", "1" : Visualizers.ParticleNebulaRainbowColors = True
                        Case Else : Visualizers.ParticleNebulaRainbowColors = False
                    End Select
                    Select Case RegSubKey.GetValue("ParticleNebulaShowBloom", "False").ToString
                        Case "True", "1" : Visualizers.ParticleNebulaShowBloom = True
                        Case Else : Visualizers.ParticleNebulaShowBloom = False
                    End Select
                    Select Case RegSubKey.GetValue("ParticleNebulaShowTrails", "False").ToString
                        Case "True", "1" : Visualizers.ParticleNebulaShowTrails = True
                        Case Else : Visualizers.ParticleNebulaShowTrails = False
                    End Select
                    Visualizers.ParticleNebulaSizeScale = CInt(Val(RegSubKey.GetValue("ParticleNebulaSizeScale", 20.ToString)))
                    Visualizers.ParticleNebulaSpawnMultiplier = CSng(Val(RegSubKey.GetValue("ParticleNebulaSpawnMultiplier", 2.0F.ToString)))
                    Visualizers.ParticleNebulaHighFrequencyBoost = CSng(Val(RegSubKey.GetValue("ParticleNebulaHighFrequencyBoost", 1.0F.ToString)))
                    Visualizers.ParticleNebulaSwirlBias = CSng(Val(RegSubKey.GetValue("ParticleNebulaSwirlBias", 0.0F.ToString)))
                    Visualizers.ParticleNebulaSwirlStrength = CSng(Val(RegSubKey.GetValue("ParticleNebulaSwirlStrength", 0.15F.ToString)))
                    Visualizers.ParticleNebulaTrailAlpha = CSng(Val(RegSubKey.GetValue("ParticleNebulaTrailAlpha", 0.5F.ToString)))
                    Visualizers.ParticleNebulaVelocityScale = CInt(Val(RegSubKey.GetValue("ParticleNebulaVelocityScale", 50.ToString)))
                    RegSubKey.Close()

                    RegSubKey.Dispose()
                    RegKey.Close()
                    RegKey.Dispose()
                    Skye.Common.Log.Write("Options Loaded (" + Skye.Common.GenerateLogTime(starttime, My.Computer.Clock.LocalTime.TimeOfDay, True) + ")")
                Catch ex As Exception
                    Skye.Common.Log.Write("Error Loading Options" + vbCr + ex.Message)
                End Try
            End Sub
            Private Shared Sub LoadPlaylists() ' Load playlists from the registry
                Dim playlistArray As String() = Skye.Common.RegistryHelper.GetStringArray("Playlists", New String() {"Default"})
                If playlistArray IsNot Nothing AndAlso playlistArray.Length > 0 Then
                    Playlists = playlistArray.ToList()
                Else
                    Playlists = New List(Of String) From {"Default"}
                End If
                If Playlists.Count = 0 Then ' Ensure safety check
                    Playlists.Add("Default")
                End If
            End Sub
            Private Shared Sub LoadSortStates()
                PlaylistSorts.Clear()
                Dim json As String = Skye.Common.RegistryHelper.GetString("PlaylistSortStates", "")
                If String.IsNullOrWhiteSpace(json) Then
                    PlaylistSorts = New Dictionary(Of String, (Integer, SortOrder))(StringComparer.OrdinalIgnoreCase)
                Else
                    Try
                        Dim options As New System.Text.Json.JsonSerializerOptions With {
                            .IncludeFields = True
                        }
                        PlaylistSorts = System.Text.Json.JsonSerializer.Deserialize(Of Dictionary(Of String, (Column As Integer, Order As SortOrder)))(json, options)
                    Catch
                        PlaylistSorts = New Dictionary(Of String, (Column As Integer, Order As SortOrder))(StringComparer.OrdinalIgnoreCase)
                    End Try
                End If
            End Sub
            Friend Shared Sub LoadDebug()
#If DEBUG Then
                'Playlists.Add("Test")
                'WatcherEnabled = True
                'WatcherUpdateLibrary = True
                'WatcherUpdatePlaylist = True
                'PlayerMetersShowHorizontal = True
                'PlayerMetersShowVertical = True
#End If
            End Sub
            Friend Shared Sub Save()
                Try
                    Dim starttime As TimeSpan = Computer.Clock.LocalTime.TimeOfDay
                    Dim RegKey As Microsoft.Win32.RegistryKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RegPath, True)
                    Dim RegSubKey As Microsoft.Win32.RegistryKey

                    ' General App Settings
                    RegKey.SetValue("Theme", Settings.Theme.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("ShowTrayIcon", Settings.ShowTrayIcon.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("MinimizeToTray", Settings.MinimizeToTray.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("SuspendOnSessionChange", Settings.SuspendOnSessionChange.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("SaveWindowMetrics", Settings.SaveWindowMetrics.ToString, Microsoft.Win32.RegistryValueKind.String)
                    Skye.Common.RegistryHelper.SetInt("DirectoryLocationX", DirectoryLocation.X)
                    Skye.Common.RegistryHelper.SetInt("DirectoryLocationY", DirectoryLocation.Y)
                    Skye.Common.RegistryHelper.SetInt("DirectorySizeX", DirectorySize.Width)
                    Skye.Common.RegistryHelper.SetInt("DirectorySizeY", DirectorySize.Height)
                    RegKey.SetValue("LogLocationX", Settings.LogLocation.X.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("LogLocationY", Settings.LogLocation.Y.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("LogSizeX", Settings.LogSize.Width.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("LogSizeY", Settings.LogSize.Height.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HelperApp1Name", Settings.HelperApp1Name, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HelperApp1Path", Settings.HelperApp1Path, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HelperApp2Name", Settings.HelperApp2Name, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HelperApp2Path", Settings.HelperApp2Path, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("ChangeLogLastVersionShown", Settings.ChangeLogLastVersionShown, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("LastUpdateCheck", Settings.LastUpdateCheck.ToString("o"), Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("LatestKnownVersion", Settings.LatestKnownVersion, Microsoft.Win32.RegistryValueKind.String)
                    Skye.Common.RegistryHelper.SetBool("EnableCompanionServer", Settings.EnableCompanionServer)
                    Skye.Common.RegistryHelper.SetInt("CompanionServerPort", Settings.CompanionServerPort)
                    Skye.Common.RegistryHelper.SetBool("EnableAudioStreaming", Settings.EnableAudioStreaming)
                    Skye.Common.RegistryHelper.SetInt("AudioStreamingPort", Settings.AudioStreamingPort)
                    Skye.Common.RegistryHelper.SetInt("AudioStreamingBitrate", CInt(Settings.AudioStreamingBitrate))
                    Skye.Common.RegistryHelper.SetBool("EnableVoiceCommands", Settings.EnableVoiceCommands)
                    Skye.Common.RegistryHelper.SetBool("VoicePushToTalk", Settings.VoicePushToTalk)

                    ' Player Settings
                    Skye.Common.RegistryHelper.SetInt("AudioOutputModule", Settings.AudioOutputModule)
                    RegKey.SetValue("PlayerLocationX", Settings.PlayerLocation.X.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("PlayerLocationY", Settings.PlayerLocation.Y.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("PlayerSizeX", Settings.PlayerSize.Width.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("PlayerSizeY", Settings.PlayerSize.Height.ToString, Microsoft.Win32.RegistryValueKind.String)
                    Skye.Common.RegistryHelper.SetInt("PlayerMiniLocationX", PlayerMiniLocation.X)
                    Skye.Common.RegistryHelper.SetInt("PlayerMiniLocationY", PlayerMiniLocation.Y)
                    RegKey.SetValue("PlayerPositionShowElapsed", Settings.PlayerPositionShowElapsed.ToString, Microsoft.Win32.RegistryValueKind.String)
                    Skye.Common.RegistryHelper.SetBool("PlayerMetersShowHorizontal", Settings.PlayerMetersShowHorizontal)
                    Skye.Common.RegistryHelper.SetBool("PlayerMetersShowVertical", Settings.PlayerMetersShowVertical)
                    RegKey.SetValue("PlayMode", Settings.PlayMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("ShowNowPlayingToast", Settings.ShowNowPlayingToast.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("NowPlayingToastLocation", Settings.NowPlayingToastLocation.ToString, Microsoft.Win32.RegistryValueKind.String)
                    Skye.Common.RegistryHelper.SetBool("ScrobbleEnabled", Settings.ScrobbleEnabled)
                    Skye.Common.RegistryHelper.SetBool("ScrobbleListenBrainzEnabled", Settings.ScrobbleListenBrainzEnabled)
                    Skye.Common.RegistryHelper.SetBool("ScrobbleListenBrainzNowPlaying", Settings.ScrobbleListenBrainzNowPlaying)
                    Skye.Common.RegistryHelper.SetString("ScrobbleListenBrainzToken", Settings.ScrobbleListenBrainzToken)

                    ' Playlist Settings
                    SavePlaylists()
                    SaveSortStates()
                    RegKey.SetValue("PlaylistTitleFormat", Settings.PlaylistTitleFormat.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("PlaylistTitleRemoveSpaces", Settings.PlaylistTitleRemoveSpaces.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("PlaylistTitleSeparator", Settings.PlaylistTitleSeparator, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("PlaylistVideoIdentifier", Settings.PlaylistVideoIdentifier, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("PlaylistDefaultAction", Settings.PlaylistDefaultAction.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("PlaylistSearchAction", Settings.PlaylistSearchAction.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("PlaylistStatusMessageDisplayTime", Settings.PlaylistStatusMessageDisplayTime.ToString, Microsoft.Win32.RegistryValueKind.String)

                    ' Library Settings
                    RegKey.SetValue("LibraryLocationX", Settings.LibraryLocation.X.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("LibraryLocationY", Settings.LibraryLocation.Y.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("LibrarySizeX", Settings.LibrarySize.Width.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("LibrarySizeY", Settings.LibrarySize.Height.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("LibrarySearchSubFolders", LibrarySearchSubFolders.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("WatcherEnabled", WatcherEnabled.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("WatcherUpdateLibrary", WatcherUpdateLibrary.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("WatcherUpdatePlaylist", WatcherUpdatePlaylist.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey = RegKey.OpenSubKey("LibraryWatchFolders", True)
                    For Each s As String In RegSubKey.GetValueNames : RegSubKey.DeleteValue(s) : Next
                    For Each s As String In LibrarySearchFolders : RegSubKey.SetValue("Folder" + Str(LibrarySearchFolders.IndexOf(s) + 1).Trim, s, Microsoft.Win32.RegistryValueKind.String) : Next
                    RegSubKey.Close()

                    ' History Settings
                    RegKey.SetValue("RandomHistoryUpdateInterval", Settings.RandomHistoryUpdateInterval.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HistoryUpdateInterval", Settings.HistoryUpdateInterval.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HistoryAutoSaveInterval", Settings.HistoryAutoSaveInterval.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HistoryViewMaxRecords", Settings.HistoryViewMaxRecords.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HistoryLocationX", Settings.HistoryLocation.X.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HistoryLocationY", Settings.HistoryLocation.Y.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HistorySizeX", Settings.HistorySize.Width.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegKey.SetValue("HistorySizeY", Settings.HistorySize.Height.ToString, Microsoft.Win32.RegistryValueKind.String)

                    ' HotKeys
                    RegistryHelper.SetInt("HotKeyVoicePushToTalkKey", CInt(HotKeyVoicePushToTalk.Key))
                    RegistryHelper.SetInt("HotKeyVoicePushToTalkKeyCode", CInt(HotKeyVoicePushToTalk.KeyCode))
                    RegistryHelper.SetInt("HotKeyVoicePushToTalkKeyMod", CInt(HotKeyVoicePushToTalk.KeyMod))

                    ' Visualizer Settings
                    RegKey.SetValue("Visualizer", Visualizer, RegistryValueKind.String)
                    RegSubKey = RegKey.OpenSubKey("Visualizers", True)
                    RegSubKey.SetValue("RainbowBarAllowMiniMode", Visualizers.RainbowBarAllowMiniMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("RainbowBarCount", Visualizers.RainbowBarCount.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("RainbowBarGain", Visualizers.RainbowBarGain.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("RainbowBarShowPeaks", Visualizers.RainbowBarShowPeaks.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("RainbowBarPeakDecaySpeed", Visualizers.RainbowBarPeakDecaySpeed.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("RainbowBarPeakThickness", Visualizers.RainbowBarPeakThickness.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("RainbowBarPeakThreshold", Visualizers.RainbowBarPeakThreshold.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("RainbowBarHueCycleSpeed", Visualizers.RainbowBarHueCycleSpeed.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ClassicSpectrumAnalyzerAllowMiniMode", Visualizers.ClassicSpectrumAnalyzerAllowMiniMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ClassicSpectrumAnalyzerBarCount", Visualizers.ClassicSpectrumAnalyzerBarCount.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ClassicSpectrumAnalyzerGain", Visualizers.ClassicSpectrumAnalyzerGain.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ClassicSpectrumAnalyzerSmoothing", Visualizers.ClassicSpectrumAnalyzerSmoothing.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ClassicSpectrumAnalyzerShowPeaks", Visualizers.ClassicSpectrumAnalyzerShowPeaks.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ClassicSpectrumAnalyzerPeakDecay", Visualizers.ClassicSpectrumAnalyzerPeakDecay.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ClassicSpectrumAnalyzerPeakHoldFrames", Visualizers.ClassicSpectrumAnalyzerPeakHoldFrames.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ClassicSpectrumAnalyzerBandMappingMode", Settings.Visualizers.ClassicSpectrumAnalyzerBandMappingMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("CircularSpectrumAllowMiniMode", Visualizers.CircularSpectrumAllowMiniMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("CircularSpectrumWeightingMode", Settings.Visualizers.CircularSpectrumWeightingMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("CircularSpectrumGain", Visualizers.CircularSpectrumGain.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("CircularSpectrumSmoothing", Visualizers.CircularSpectrumSmoothing.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("CircularSpectrumLineWidth", Visualizers.CircularSpectrumLineWidth.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("CircularSpectrumRadiusFactor", Visualizers.CircularSpectrumRadiusFactor.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("CircularSpectrumFill", Visualizers.CircularSpectrumFill.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("WaveformAllowMiniMode", Visualizers.WaveformAllowMiniMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("WaveformFill", Visualizers.WaveformFill.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("OscilloscopeAllowMiniMode", Visualizers.OscilloscopeAllowMiniMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("OscilloscopeChannelMode", Settings.Visualizers.OscilloscopeChannelMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("OscilloscopeGain", Visualizers.OscilloscopeGain.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("OscilloscopeSmoothing", Visualizers.OscilloscopeSmoothing.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("OscilloscopeLineWidth", Visualizers.OscilloscopeLineWidth.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("OscilloscopeEnableGlow", Visualizers.OscilloscopeEnableGlow.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("OscilloscopeFadeAlpha", Visualizers.OscilloscopeFadeAlpha.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("FractalCloudAllowMiniMode", Visualizers.FractalCloudAllowMiniMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("FractalCloudPalette", Visualizers.FractalCloudPalette.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("FractalCloudSwirlSpeedBase", Visualizers.FractalCloudSwirlSpeedBase.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("FractalCloudSwirlSpeedAudioFactor", Visualizers.FractalCloudSwirlSpeedAudioFactor.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("FractalCloudTimeIncrement", Visualizers.FractalCloudTimeIncrement.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("HyperspaceTunnelAllowMiniMode", Visualizers.HyperspaceTunnelAllowMiniMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("HyperspaceTunnelParticleCount", Visualizers.HyperspaceTunnelParticleCount.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("HyperspaceTunnelSwirlSpeedBase", Visualizers.HyperspaceTunnelSwirlSpeedBase.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("HyperspaceTunnelSwirlSpeedAudioFactor", Visualizers.HyperspaceTunnelSwirlSpeedAudioFactor.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("HyperspaceTunnelParticleSpeedBase", Visualizers.HyperspaceTunnelParticleSpeedBase.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("HyperspaceTunnelParticleSpeedAudioFactor", Visualizers.HyperspaceTunnelParticleSpeedAudioFactor.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("StarFieldAllowMiniMode", Visualizers.StarFieldAllowMiniMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("StarFieldStarCount", Visualizers.StarFieldStarCount.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("StarFieldBaseSpeed", Visualizers.StarFieldBaseSpeed.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("StarFieldAudioSpeedFactor", Visualizers.StarFieldAudioSpeedFactor.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("StarFieldMaxStarSize", Visualizers.StarFieldMaxStarSize.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaAllowMiniMode", Visualizers.ParticleNebulaAllowMiniMode.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaActivePalettePreset", Settings.Visualizers.ParticleNebulaActivePalettePreset.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaBloomIntensity", Settings.Visualizers.ParticleNebulaBloomIntensity.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaBloomRadius", Settings.Visualizers.ParticleNebulaBloomRadius.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaFadeRate", Settings.Visualizers.ParticleNebulaFadeRate.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaFadeTrails", Settings.Visualizers.ParticleNebulaFadeTrails.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaRainbowColors", Settings.Visualizers.ParticleNebulaRainbowColors.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaShowBloom", Settings.Visualizers.ParticleNebulaShowBloom.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaShowTrails", Settings.Visualizers.ParticleNebulaShowTrails.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaSizeScale", Settings.Visualizers.ParticleNebulaSizeScale.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaSpawnMultiplier", Settings.Visualizers.ParticleNebulaSpawnMultiplier.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaHighFrequencyBoost", Settings.Visualizers.ParticleNebulaHighFrequencyBoost.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaSwirlBias", Settings.Visualizers.ParticleNebulaSwirlBias.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaSwirlStrength", Settings.Visualizers.ParticleNebulaSwirlStrength.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaTrailAlpha", Settings.Visualizers.ParticleNebulaTrailAlpha.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.SetValue("ParticleNebulaVelocityScale", Settings.Visualizers.ParticleNebulaVelocityScale.ToString, Microsoft.Win32.RegistryValueKind.String)
                    RegSubKey.Close()

                    RegKey.Flush()
                    RegSubKey.Dispose()
                    RegKey.Close()
                    RegKey.Dispose()
                    Skye.Common.Log.Write("Options Saved (" + Skye.Common.GenerateLogTime(starttime, My.Computer.Clock.LocalTime.TimeOfDay, True) + ")")
                Catch ex As Exception
                    Skye.Common.Log.Write("Error Saving Options" + vbCr + ex.Message)
                End Try
            End Sub
            Private Shared Sub SavePlaylists() ' Save playlists to the registry
                Dim playlistArray As String() = Playlists.ToArray()
                RegistryHelper.SetStringArray("Playlists", playlistArray)
            End Sub
            Friend Shared Sub SaveSortStates()
                Try
                    Dim options As New System.Text.Json.JsonSerializerOptions With {
                        .IncludeFields = True
                    }
                    Dim json As String = System.Text.Json.JsonSerializer.Serialize(PlaylistSorts, options)
                    Skye.Common.RegistryHelper.SetString("PlaylistSortStates", json)
                Catch
                End Try
            End Sub
        End Class

        ' Interfaces
        Friend Interface IAccentable
            Sub SetAccentColor()
        End Interface
        Friend Interface IPlaylistIOFormat
            ReadOnly Property Name As String
            ReadOnly Property FileExtension As String
            Function Import(path As String) As List(Of PlaylistItemType)
            Sub Export(path As String, items As IEnumerable(Of PlaylistItemType))
        End Interface
        Private MustInherit Class PlaylistIOFormatM3UBase
            Implements IPlaylistIOFormat

            Public MustOverride ReadOnly Property Name As String Implements IPlaylistIOFormat.Name
            Public MustOverride ReadOnly Property FileExtension As String Implements IPlaylistIOFormat.FileExtension

            Public Function Import(path As String) As List(Of PlaylistItemType) Implements IPlaylistIOFormat.Import
                Dim items As New List(Of PlaylistItemType)
                Dim pendingTitle As String = Nothing

                For Each line In IO.File.ReadAllLines(path, System.Text.Encoding.UTF8)
                    If String.IsNullOrWhiteSpace(line) Then Continue For

                    If line.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase) Then
                        ' Format: #EXTINF:duration,Title
                        Dim parts = line.Split(","c, 2)
                        If parts.Length = 2 Then
                            pendingTitle = parts(1).Trim()
                        End If

                    ElseIf Not line.StartsWith("#") Then
                        ' This is a file path
                        Dim title = If(pendingTitle, IO.Path.GetFileNameWithoutExtension(line))
                        items.Add(New PlaylistItemType With {.Path = line, .Title = title})
                        pendingTitle = Nothing
                    End If
                Next

                Return items
            End Function
            Public Sub Export(path As String, items As IEnumerable(Of PlaylistItemType)) Implements IPlaylistIOFormat.Export
                Using writer As New IO.StreamWriter(path, False, System.Text.Encoding.UTF8)
                    writer.WriteLine("#EXTM3U")
                    For Each item In items
                        ' Write EXTINF with -1 duration (unknown) and title
                        writer.WriteLine($"#EXTINF:-1,{item.Title}")
                        writer.WriteLine(item.Path)
                    Next
                End Using
            End Sub

        End Class
        Private Class PlaylistIOFormatM3U
            Inherits PlaylistIOFormatM3UBase
            Public Overrides ReadOnly Property Name As String = "M3U Playlist"
            Public Overrides ReadOnly Property FileExtension As String = "m3u"
        End Class
        Private Class PlaylistIOFormatM3U8
            Inherits PlaylistIOFormatM3UBase
            Public Overrides ReadOnly Property Name As String = "M3U8 Playlist"
            Public Overrides ReadOnly Property FileExtension As String = "m3u8"
        End Class
        Private Class PlaylistIOFormatPLS
            Implements IPlaylistIOFormat

            Public ReadOnly Property Name As String Implements IPlaylistIOFormat.Name
                Get
                    Return "PLS Playlist"
                End Get
            End Property
            Public ReadOnly Property FileExtension As String Implements IPlaylistIOFormat.FileExtension
                Get
                    Return "pls"
                End Get
            End Property

            Public Function Import(path As String) As List(Of PlaylistItemType) Implements IPlaylistIOFormat.Import
                Dim items As New List(Of PlaylistItemType)

                'Dictionary to hold grouped entries
                Dim files As New Dictionary(Of Integer, String)
                Dim titles As New Dictionary(Of Integer, String)

                For Each line In IO.File.ReadAllLines(path, System.Text.Encoding.UTF8)
                    If line.StartsWith("File", StringComparison.OrdinalIgnoreCase) Then
                        Dim idx = Integer.Parse(line.Substring(4, line.IndexOf("="c) - 4))
                        files(idx) = line.Substring(line.IndexOf("="c) + 1).Trim()
                    ElseIf line.StartsWith("Title", StringComparison.OrdinalIgnoreCase) Then
                        Dim idx = Integer.Parse(line.Substring(5, line.IndexOf("="c) - 5))
                        titles(idx) = line.Substring(line.IndexOf("="c) + 1).Trim()
                    End If
                Next

                'Build items in order
                For Each kvp In files.OrderBy(Function(f) f.Key)
                    Dim idx = kvp.Key
                    Dim pathVal = kvp.Value
                    Dim titleVal As String = Nothing
                    titles.TryGetValue(idx, titleVal)
                    If String.IsNullOrEmpty(titleVal) Then
                        titleVal = IO.Path.GetFileNameWithoutExtension(pathVal)
                    End If
                    items.Add(New PlaylistItemType With {.Path = pathVal, .Title = titleVal})
                Next

                Return items
            End Function
            Public Sub Export(path As String, items As IEnumerable(Of PlaylistItemType)) Implements IPlaylistIOFormat.Export
                Using writer As New IO.StreamWriter(path, False, System.Text.Encoding.UTF8)
                    writer.WriteLine("[playlist]")
                    Dim index As Integer = 1
                    For Each item In items
                        writer.WriteLine($"File{index}={item.Path}")
                        writer.WriteLine($"Title{index}={item.Title}")
                        writer.WriteLine($"Length{index}=-1") ' Unknown length
                        index += 1
                    Next
                    writer.WriteLine($"NumberOfEntries={index - 1}")
                    writer.WriteLine("Version=2")
                End Using
            End Sub

        End Class
        Private Class PlaylistIOFormatXSPF
            Implements IPlaylistIOFormat

            Public ReadOnly Property Name As String Implements IPlaylistIOFormat.Name
                Get
                    Return "XSPF Playlist"
                End Get
            End Property
            Public ReadOnly Property FileExtension As String Implements IPlaylistIOFormat.FileExtension
                Get
                    Return "xspf"
                End Get
            End Property

            Public Function Import(path As String) As List(Of PlaylistItemType) Implements IPlaylistIOFormat.Import
                Dim items As New List(Of PlaylistItemType)
                Dim doc As XDocument = XDocument.Load(path)
                Dim ns As XNamespace = "http://xspf.org/ns/0/"

                For Each track In doc.Descendants(ns + "track")
                    Dim loc = track.Element(ns + "location")?.Value
                    Dim title = track.Element(ns + "title")?.Value

                    If Not String.IsNullOrEmpty(loc) Then
                        ' Convert URI back to local path if possible
                        Dim pathVal As String = loc
                        If pathVal.StartsWith("file://", StringComparison.OrdinalIgnoreCase) Then
                            pathVal = New Uri(pathVal).LocalPath
                        End If

                        If String.IsNullOrEmpty(title) Then
                            title = IO.Path.GetFileNameWithoutExtension(pathVal)
                        End If

                        items.Add(New PlaylistItemType With {.Path = pathVal, .Title = title})
                    End If
                Next

                Return items
            End Function
            Public Sub Export(path As String, items As IEnumerable(Of PlaylistItemType)) Implements IPlaylistIOFormat.Export
                Dim ns As XNamespace = "http://xspf.org/ns/0/"
                Dim doc As New XDocument(
            New XElement(ns + "playlist",
                New XAttribute("version", "1"),
                New XAttribute(XNamespace.Xmlns + "xspf", ns),
                New XElement(ns + "trackList",
                    From item In items
                    Select New XElement(ns + "track",
                        New XElement(ns + "location", New Uri(item.Path).AbsoluteUri),
                        New XElement(ns + "title", item.Title)
                            )
                        )
                    )
                )
                doc.Save(path)
            End Sub

        End Class
        Private Class PlaylistIOFormatWPL
            Implements IPlaylistIOFormat

            Public ReadOnly Property Name As String Implements IPlaylistIOFormat.Name
                Get
                    Return "Windows Media Player Playlist"
                End Get
            End Property
            Public ReadOnly Property FileExtension As String Implements IPlaylistIOFormat.FileExtension
                Get
                    Return "wpl"
                End Get
            End Property

            Public Function Import(path As String) As List(Of PlaylistItemType) Implements IPlaylistIOFormat.Import
                Dim items As New List(Of PlaylistItemType)
                Dim doc As XDocument = XDocument.Load(path)

                'WPL uses no namespace, so we can just query elements directly
                For Each mediaelement In doc.Descendants("media")
                    Dim src = mediaelement.Attribute("src")?.Value
                    If Not String.IsNullOrEmpty(src) Then
                        Dim title = IO.Path.GetFileNameWithoutExtension(src)
                        items.Add(New PlaylistItemType With {.Path = src, .Title = title})
                    End If
                Next

                Return items
            End Function
            Public Sub Export(path As String, items As IEnumerable(Of PlaylistItemType)) Implements IPlaylistIOFormat.Export
                Dim doc As New XDocument(
                    New XElement("smil",
                    New XElement("head",
                    New XElement("meta",
                    New XAttribute("name", "Generator"),
                    New XAttribute("content", "SkyeMusic")
                    ),
                    New XElement("title", "Playlist Export")
                    ),
                    New XElement("body",
                    New XElement("seq",
                        From item In items
                        Select New XElement("media",
                            New XAttribute("src", item.Path)
                                    )
                                )
                            )
                        )
                    )
                doc.Save(path)
            End Sub
        End Class
        Private Class PlaylistIOFormatASX
            Implements IPlaylistIOFormat

            Public ReadOnly Property Name As String Implements IPlaylistIOFormat.Name
                Get
                    Return "ASX Playlist"
                End Get
            End Property
            Public ReadOnly Property FileExtension As String Implements IPlaylistIOFormat.FileExtension
                Get
                    Return "asx"
                End Get
            End Property

            Public Function Import(path As String) As List(Of PlaylistItemType) Implements IPlaylistIOFormat.Import
                Dim items As New List(Of PlaylistItemType)
                Dim doc As XDocument = XDocument.Load(path)

                For Each entry In doc.Descendants("entry")
                    Dim href = entry.Element("ref")?.Attribute("href")?.Value
                    Dim title = entry.Element("title")?.Value
                    If Not String.IsNullOrEmpty(href) Then
                        If String.IsNullOrEmpty(title) Then
                            title = IO.Path.GetFileNameWithoutExtension(href)
                        End If
                        items.Add(New PlaylistItemType With {.Path = href, .Title = title})
                    End If
                Next

                Return items
            End Function
            Public Sub Export(path As String, items As IEnumerable(Of PlaylistItemType)) Implements IPlaylistIOFormat.Export
                Dim doc As New XDocument(
                    New XElement("asx",
                    New XAttribute("version", "3.0"),
                    From item In items
                    Select New XElement("entry",
                        New XElement("title", item.Title),
                        New XElement("ref", New XAttribute("href", item.Path))
                            )
                        )
                    )
                doc.Save(path)
            End Sub
        End Class
        Private Class PlaylistIOFormatJSON
            Implements IPlaylistIOFormat

            Public ReadOnly Property Name As String Implements IPlaylistIOFormat.Name
                Get
                    Return "JSON Playlist"
                End Get
            End Property
            Public ReadOnly Property FileExtension As String Implements IPlaylistIOFormat.FileExtension
                Get
                    Return "json"
                End Get
            End Property

            Public Function Import(path As String) As List(Of PlaylistItemType) Implements IPlaylistIOFormat.Import
                Dim items As New List(Of PlaylistItemType)
                Dim json = IO.File.ReadAllText(path, System.Text.Encoding.UTF8)
                Dim options As New System.Text.Json.JsonSerializerOptions With {
                    .PropertyNameCaseInsensitive = True,
                    .IncludeFields = True}
                Dim parsed = System.Text.Json.JsonSerializer.Deserialize(Of List(Of PlaylistItemType))(json, options)
                If parsed IsNot Nothing Then items.AddRange(parsed)
                Return items
            End Function
            Public Sub Export(path As String, items As IEnumerable(Of PlaylistItemType)) Implements IPlaylistIOFormat.Export
                Dim options As New System.Text.Json.JsonSerializerOptions With {
                    .WriteIndented = True,
                    .IncludeFields = True}
                Dim json = System.Text.Json.JsonSerializer.Serialize(items, options)
                IO.File.WriteAllText(path, json, System.Text.Encoding.UTF8)
            End Sub

        End Class
        Friend Class PlaylistIO
            Public Shared ReadOnly Formats As New List(Of IPlaylistIOFormat) From {
                New PlaylistIOFormatM3U(),
                New PlaylistIOFormatM3U8(),
                New PlaylistIOFormatPLS,
                New PlaylistIOFormatXSPF(),
                New PlaylistIOFormatWPL(),
                New PlaylistIOFormatASX(),
                New PlaylistIOFormatJSON()}       'Add new formats here later
            Public Shared Function Import(path As String) As List(Of PlaylistItemType)
                Dim fmt = Formats.FirstOrDefault(Function(f) path.EndsWith(f.FileExtension, StringComparison.OrdinalIgnoreCase))
                If fmt Is Nothing Then
                    Skye.Common.Log.Write("Playlist Import: Unknown Playlist Format")
                    Return New List(Of PlaylistItemType)
                End If
                Try
                    Return fmt.Import(path)
                Catch ex As Exception
                    Skye.Common.Log.Write($"{fmt.Name} Import Failed ({If(String.IsNullOrEmpty(path), "<no path provided>", path)}): {ex.Message}")
                    Return New List(Of PlaylistItemType)
                End Try
            End Function
            Public Shared Function Export(path As String, items As IEnumerable(Of PlaylistItemType)) As Boolean
                Dim fmt = Formats.FirstOrDefault(Function(f) path.EndsWith(f.FileExtension, StringComparison.OrdinalIgnoreCase))
                If fmt Is Nothing Then
                    Skye.Common.Log.Write("Playlist Export: Unknown Playlist Format")
                    Return False
                End If
                Try
                    fmt.Export(path, items)
                    Return True
                Catch ex As Exception
                    Skye.Common.Log.Write($"{fmt.Name} Export Failed ({If(String.IsNullOrEmpty(path), "<no path provided>", path)}): {ex.Message}")
                    Return False
                End Try
            End Function
        End Class

        ' Classes
        Friend Class ListViewItemStringComparer
            Implements IComparer

            Private ReadOnly col As Integer
            Private ReadOnly sort As SortOrder

            Public Sub New(column As Integer, sortorder As SortOrder)
                col = column
                sort = sortorder
            End Sub
            Public Function Compare(x As Object, y As Object) As Integer Implements System.Collections.IComparer.Compare
                Dim returnVal As Integer
                returnVal = String.Compare(CType(x, ListViewItem).SubItems(col).Text, CType(y, ListViewItem).SubItems(col).Text)
                If sort = SortOrder.Descending Then returnVal *= -1
                Return returnVal
            End Function

        End Class
        Friend Class ListViewItemNumberComparer
            Implements IComparer

            Private ReadOnly col As Integer
            Private ReadOnly sort As SortOrder

            Public Sub New(column As Integer, sortorder As SortOrder)
                col = column
                sort = sortorder
            End Sub
            Public Function Compare(x As Object, y As Object) As Integer Implements System.Collections.IComparer.Compare
                Dim returnval As Integer
                Dim valx As Integer
                Dim valy As Integer
                If Integer.TryParse(CType(x, ListViewItem).SubItems(col).Text, valx) AndAlso Integer.TryParse(CType(y, ListViewItem).SubItems(col).Text, valy) Then
                    returnval = valx.CompareTo(valy)
                    If sort = SortOrder.Descending Then
                        Return -returnval
                    Else
                        Return returnval
                    End If
                Else
                    returnval = String.Compare(CType(x, ListViewItem).SubItems(col).Text, CType(y, ListViewItem).SubItems(col).Text)
                    If sort = SortOrder.Descending Then
                        Return -returnval
                    Else
                        Return returnval
                    End If
                End If
            End Function

        End Class
        Friend Class ListViewItemDateComparer
            Implements IComparer

            Private ReadOnly col As Integer
            Private ReadOnly sort As SortOrder

            Public Sub New(column As Integer, sortorder As SortOrder)
                col = column
                sort = sortorder
            End Sub
            Public Function Compare(x As Object, y As Object) As Integer Implements System.Collections.IComparer.Compare
                Dim returnval As Integer
                Dim datex As DateTime
                Dim datey As DateTime
                If DateTime.TryParse(CType(x, ListViewItem).SubItems(col).Text, datex) AndAlso DateTime.TryParse(CType(y, ListViewItem).SubItems(col).Text, datey) Then
                    returnval = datex.CompareTo(datey)
                    If sort = SortOrder.Descending Then
                        Return -returnval
                    Else
                        Return returnval
                    End If
                Else
                    returnval = String.Compare(CType(x, ListViewItem).SubItems(col).Text, CType(y, ListViewItem).SubItems(col).Text)
                    If sort = SortOrder.Descending Then
                        Return -returnval
                    Else
                        Return returnval
                    End If
                End If
            End Function

        End Class
        Friend Class SkyeMenuRenderer
            Inherits ToolStripProfessionalRenderer

            Private ReadOnly _back As Color
            Private ReadOnly _hover As Color
            Private ReadOnly _border As Color
            Private ReadOnly _text As Color
            Private ReadOnly _separator As Color

            Public Sub New(back As Color, hover As Color, border As Color, text As Color, separator As Color)
                MyBase.New(New SkyeColorTable(back, hover, border, separator))
                _back = back
                _hover = hover
                _border = border
                _text = text
                _separator = separator
            End Sub
            Protected Overrides Sub OnRenderItemText(e As ToolStripItemTextRenderEventArgs)
                e.TextColor = _text
                MyBase.OnRenderItemText(e)
            End Sub
            Protected Overrides Sub OnRenderMenuItemBackground(e As ToolStripItemRenderEventArgs)
                Dim item = e.Item

                ' Only customize when hovered or pressed
                If item.Selected OrElse item.Pressed Then
                    Dim g = e.Graphics
                    Dim bounds = New Rectangle(New Point(1, 0), item.Size)

                    Dim backColor As Color = If(item.Selected, CType(Me.ColorTable, SkyeColorTable).MenuItemSelected, CType(Me.ColorTable, SkyeColorTable).ToolStripDropDownBackground)

                    Using b As New SolidBrush(backColor)
                        g.FillRectangle(b, bounds)
                    End Using

                    ' Optional draw border if you want
                    Using p As New Pen(CType(Me.ColorTable, SkyeColorTable).MenuItemBorder)
                        g.DrawRectangle(p, 0, 0, bounds.Width - 1, bounds.Height - 1)
                    End Using
                Else
                    ' Let the default behavior handle idle state (no forced background)
                    MyBase.OnRenderMenuItemBackground(e)
                End If
            End Sub
            Protected Overrides Sub OnRenderToolStripBorder(e As ToolStripRenderEventArgs)
                ' Skip drawing a border for the MenuStrip itself
                If TypeOf e.ToolStrip Is MenuStrip Then
                    Return
                End If

                ' Draw border for dropdown menus and context menus
                Dim borderColor As Color = CType(Me.ColorTable, SkyeColorTable).MenuItemBorder

                Using p As New Pen(borderColor)
                    Dim r = New Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1)
                    e.Graphics.DrawRectangle(p, r)
                End Using
            End Sub
            Protected Overrides Sub OnRenderImageMargin(e As ToolStripRenderEventArgs)
                Using b As New SolidBrush(CType(Me.ColorTable, SkyeColorTable).BackColor)
                    e.Graphics.FillRectangle(b, e.AffectedBounds)
                End Using
            End Sub
        End Class
        Friend Class SkyeColorTable
            Inherits ProfessionalColorTable

            Private ReadOnly _back As Color
            Private ReadOnly _hover As Color
            Private ReadOnly _border As Color
            Private ReadOnly _separator As Color

            Public Overrides ReadOnly Property ToolStripDropDownBackground As Color
                Get
                    Return _back
                End Get
            End Property
            Public Overrides ReadOnly Property MenuItemSelected As Color
                Get
                    Return _hover
                End Get
            End Property
            Public Overrides ReadOnly Property MenuItemBorder As Color
                Get
                    Return _border
                End Get
            End Property
            Public Overrides ReadOnly Property SeparatorDark As Color
                Get
                    Return _separator
                End Get
            End Property
            Public ReadOnly Property BackColor As Color
                Get
                    Return _back
                End Get
            End Property
            Public Overrides ReadOnly Property ToolStripGradientBegin As Color
                Get
                    Return _back
                End Get
            End Property
            Public Overrides ReadOnly Property ToolStripGradientMiddle As Color
                Get
                    Return _back
                End Get
            End Property
            Public Overrides ReadOnly Property ToolStripGradientEnd As Color
                Get
                    Return _back
                End Get
            End Property

            Public Sub New(back As Color, hover As Color, border As Color, separator As Color)
                _back = back
                _hover = hover
                _border = border
                _separator = separator
            End Sub

        End Class

        ' CONTROL EVENTS
        Private Sub NIApp_Opening(sender As Object, e As System.ComponentModel.CancelEventArgs)
            Dim miPlayer As ToolStripMenuItem = DirectCast(NIApp.ContextMenuStrip.Items("NIApp_MIPlayer"), ToolStripMenuItem)
            If FrmPlayer.Visible Then
                miPlayer.Checked = True
            Else
                miPlayer.Checked = False
            End If
            Dim miPlay As ToolStripMenuItem = DirectCast(NIApp.ContextMenuStrip.Items("NIApp_MIPlay"), ToolStripMenuItem)
            Select Case FrmPlayer.PlayState
                Case PlayStates.Playing
                    miPlay.Text = "Pause"
                    miPlay.Image = ResizeImage(CurrentTheme.PlayerPause, 16)
                Case PlayStates.Paused, PlayStates.Stopped
                    miPlay.Text = "Play"
                    miPlay.Image = ResizeImage(CurrentTheme.PlayerPlay, 16)
            End Select
            Dim miStop As ToolStripMenuItem = DirectCast(NIApp.ContextMenuStrip.Items("NIApp_MIStop"), ToolStripMenuItem)
            miStop.Image = ResizeImage(CurrentTheme.PlayerStop, 16)
            Dim miPrevious As ToolStripMenuItem = DirectCast(NIApp.ContextMenuStrip.Items("NIApp_MIPrevious"), ToolStripMenuItem)
            miPrevious.Image = ResizeImage(CurrentTheme.PlayerPrevious, 16)
            Dim miNext As ToolStripMenuItem = DirectCast(NIApp.ContextMenuStrip.Items("NIApp_MINext"), ToolStripMenuItem)
            miNext.Image = ResizeImage(CurrentTheme.PlayerNext, 16)
        End Sub
        Private Sub NIApp_MouseUp(sender As Object, e As MouseEventArgs)
            If e.Button = MouseButtons.Left Then
                clickCount += 1
                NIAppClickTimer.Stop()
                NIAppClickTimer.Start()
            End If
        End Sub
        Private Sub NIApp_MIPlay_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    FrmPlayer.TogglePlay()
                Case MouseButtons.Right
            End Select
        End Sub
        Private Sub NIApp_MIStop_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    FrmPlayer.UserStopPlay()
                Case MouseButtons.Right
            End Select
        End Sub
        Private Sub NIApp_MIPrevious_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    FrmPlayer.PlayPrevious()
                Case MouseButtons.Right
            End Select
        End Sub
        Private Sub NIApp_MINext_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    FrmPlayer.PlayNext()
                Case MouseButtons.Right
            End Select
        End Sub
        Private Sub NIApp_MIAbout_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    ShowAbout(True)
                Case MouseButtons.Right
            End Select
        End Sub
        Private Sub NIApp_MIPlayer_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    If PlayerIsMiniMode Then
                        SetMiniPlayer() ' MiniPlayer is active → switch back to full player
                    Else
                        FrmPlayer.TogglePlayer() ' Full player mode → toggle tray visibility
                    End If
                Case MouseButtons.Right
            End Select
        End Sub
        Private Sub NIApp_MILibrary_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    ShowLibrary()
                Case MouseButtons.Right
            End Select
        End Sub
        Private Sub NIApp_MIHistory_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    ShowHistory()
                Case MouseButtons.Right
            End Select
        End Sub
        Private Sub NIApp_MISettings_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    ShowOptions(True)
                Case MouseButtons.Right
            End Select
        End Sub
        Private Sub NIApp_MIHelp_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    ShowHelp()
                Case MouseButtons.Right
            End Select
        End Sub
        Private Sub NIApp_MIExit_MouseDown(sender As Object, e As MouseEventArgs)
            Select Case e.Button
                Case MouseButtons.Left
                    ExitApp()
                Case MouseButtons.Right
            End Select
        End Sub

        ' HANDLERS
        Private Sub NIAppClickTimer_Tick(sender As Object, e As EventArgs) Handles NIAppClickTimer.Tick
            NIAppClickTimer.Stop()

            Select Case clickCount
                Case 1
                    ' Single-click
                    FrmPlayer.TogglePlayer()
                Case >= 2
                    ' Double-click (or more)
                    SetMiniPlayer()
            End Select

            clickCount = 0
        End Sub
        Private Sub TimerScreenSaverWatcher_Tick(ByVal sender As Object, ByVal e As EventArgs) Handles TimerScreenSaverWatcher.Tick
            Static ssStatus As Boolean
            Skye.WinAPI.SystemParametersInfo(Skye.WinAPI.SPI_GETSCREENSAVERRUNNING, 0, ssStatus, 0)
            Select Case ssStatus
                Case True
                    If Not ScreenSaverActive Then
                        ScreenSaverActive = True
                        Debug.Print("ScreenSaver Activated @ " + Now.ToString)
                        Skye.Common.Log.Write("ScreenSaver Activated @ " + Now.ToString)
                        SessionSuspended()
                    End If
                Case False
                    If ScreenSaverActive Then
                        ScreenSaverActive = False
                        Debug.Print("ScreenSaver Deactivated @ " + Now.ToString)
                        Skye.Common.Log.Write("ScreenSaver Deactivated @ " + Now.ToString)
                    End If
            End Select
        End Sub
        Private Sub SessionSwitchHandler(sender As Object, e As Microsoft.Win32.SessionSwitchEventArgs)
            Select Case e.Reason
                Case Microsoft.Win32.SessionSwitchReason.SessionLock
                    ScreenLocked = True
                    Debug.Print("Screen Locked @ " & Now)
                    Skye.Common.Log.Write("Screen Locked @ " & Now)
                    SessionSuspended()
                Case Microsoft.Win32.SessionSwitchReason.SessionUnlock
                    ScreenLocked = False
                    Debug.Print("Screen Unlocked @ " & Now)
                    Skye.Common.Log.Write("Screen Unlocked @ " & Now)
            End Select
        End Sub
        Private Sub Watcher_Created(sender As Object, e As FileSystemEventArgs)
            QueueWatcherWork(e.FullPath)
            Debug.Print("File Created: " + e.FullPath)
        End Sub
        Private Sub Watcher_Renamed(sender As Object, e As RenamedEventArgs)
            QueueWatcherWork(e.OldFullPath)
            QueueWatcherWork(e.FullPath)
            Debug.Print("File Renamed: " + e.OldFullPath + " to " + e.FullPath)
        End Sub
        Private Sub Watcher_Deleted(sender As Object, e As FileSystemEventArgs)
            QueueWatcherWork(e.FullPath)
            Debug.Print("File Deleted: " + e.FullPath)
        End Sub
        Private Sub Watcher_Changed(sender As Object, e As FileSystemEventArgs)
            QueueWatcherWork(e.FullPath)
            Debug.Print("File Changed: " + e.FullPath)
        End Sub
        Private Sub WatcherWorkTimer_Elapsed(sender As Object, e As Timers.ElapsedEventArgs) Handles WatcherWorkTimer.Elapsed

            Dim workItems As List(Of String)
            SyncLock WatcherWorkList
                workItems = WatcherWorkList.ToList()
                WatcherWorkList.Clear()
            End SyncLock

            WatcherDoWork(workItems)

        End Sub
        Private Sub TimerHistoryUpdate_Tick(ByVal sender As Object, ByVal e As EventArgs) Handles TimerHistoryUpdate.Tick
            TimerHistoryUpdate.Stop()
            UpdateHistory()
        End Sub
        Private Sub TimerRandomHistoryUpdate_Tick(ByVal sender As Object, ByVal e As EventArgs) Handles TimerRandomHistoryUpdate.Tick
            TimerRandomHistoryUpdate.Stop()
            UpdateRandomHistory()
        End Sub
        Private Sub TimerHistoryAutoSave_Tick(ByVal sender As Object, ByVal e As EventArgs) Handles TimerHistoryAutoSave.Tick
            If HistoryChanged Then
                HistoryChanged = False
                SaveHistory()
            End If
        End Sub
        Private Sub OnSystemVolumeChanged(newVolume As Integer)
            If CompanionServerRunning Then
                CompanionControlServer.Broadcast($"VOL|{newVolume}")
            End If
        End Sub
        Private Sub OnSystemMuteChanged(isMuted As Boolean)
            If CompanionServerRunning Then
                CompanionControlServer.Broadcast($"MUTE|{isMuted.ToString().ToLower()}")
            End If
        End Sub
        Private Sub VoicePushToTalkTimer_Tick(ByVal sender As Object, ByVal e As EventArgs) Handles VoicePushToTalkTimer.Tick
            'Debug.WriteLine("[PTT TIMEOUT] No speech command detected within 5 seconds. Auto-closing listener.")
            VoicePushToTalkActive = False
        End Sub

        ' METHODS
        Friend Sub InitializeAppPreStartup()
#If DEBUG Then
            Dim baseName As String = My.Application.Info.ProductName & "DEV"
#Else
            Dim baseName As String = My.Application.Info.ProductName
#End If

            ' Phase 1: Logging Subsystem
            Try
                Skye.Common.Log.Initialize(baseName)
                Skye.Common.RegistryHelper.BaseKey = "Software\" & baseName
                Skye.Common.Log.Write(My.Application.Info.ProductName & " Started")
            Catch ex As Exception
                System.Diagnostics.Trace.WriteLine($"Failed To Initialize Logging: {ex.Message}")
                MessageBox.Show($"Application Failed To Initialize Logger:{Environment.NewLine}{ex.Message}", "Startup Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
                Environment.Exit(1)
                Return
            End Try

            ' Phase 2: Storage Lockout Verification
            If String.IsNullOrEmpty(App.UserPath) Then
                MessageBox.Show(
            $"Critical Error: {My.Application.Info.ProductName} was unable to access its local storage directory." & vbCrLf & vbCrLf &
            "This is usually caused by temporary file locks, security software, or folder permission issues." & vbCrLf & vbCrLf &
            "The application will now exit.",
            $"{My.Application.Info.ProductName} - Storage Access Error",
            MessageBoxButtons.OK,
            MessageBoxIcon.Stop
        )
                Environment.Exit(1)
                Return
            End If

            ' Phase 3: Core Libraries & Engines Initialization
            Try
                Application.appsplash.UpdateStatus("Warming Up Audio Engine...")
                Text.Encoding.RegisterProvider(Text.CodePagesEncodingProvider.Instance)
                LicenseKey.RegisterSyncfusionLicense()
                LibVLCSharp.Shared.Core.Initialize()
                Http.DefaultRequestHeaders.UserAgent.ParseAdd("SkyeMusic/1.0")
            Catch ex As Exception
                Skye.Common.Log.Write($"Audio Engine Initialization Error: {ex}")
                MessageBox.Show($"Failed to initialize core components (LibVLC/Syncfusion):{Environment.NewLine}{ex.Message}", "Initialization Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
                Environment.Exit(1)
                Return
            End Try

            ' Phase 4: Settings & Data Loading
            Try
                Application.appsplash.UpdateStatus("Loading Settings...")
                Settings.Load()
                Settings.LoadDebug()
                CurrentTheme = GetCurrentThemeProperties()
                LoadHistory()
                LoadPlayHistoryDatabase()
                InitializeHistoryDatabaseOnStartup()
                GenerateHotKeyList()
                SetHistoryAutoSaveTimer()
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Loading App Settings/Database: {ex}")
                MessageBox.Show($"Warning: Failed to load user history or settings database.{Environment.NewLine}{ex.Message}", "Data Load Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                ' Non-fatal: Allow application to proceed with defaults if desired, or call Environment.Exit(1) if mandatory
            End Try

            ' Phase 5: UI & Dictionary Setup
            Try
                SetupExtensionDictionaries()
                Application.appsplash.UpdateStatus("Starting App...")
                InitializeNotifyIcon()
            Catch ex As Exception
                Skye.Common.Log.Write($"UI Initialization Error: {ex}")
                MessageBox.Show($"An Error Occurred While Starting The UI Components:{Environment.NewLine}{ex.Message}", "Startup Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try

        End Sub
        Friend Sub InitializeAppPostStartup()

            ' 1. Global Hotkeys
            Try
                RegisterHotKeys()
            Catch ex As Exception
                Skye.Common.Log.Write($"HotKey Registration Error: {ex}")
            End Try

            ' 2. Library Form Pre-Initialization (No Flash / No Show/Hide Hack)
            Try
                FrmLibrary = New Library()
                With App.FrmLibrary ' This is to ensure that the form is fully initialized without flashing on the screen, for FileSystemWatcher and controls to work properly
                    .Opacity = 0
                    .Show()
                    .Hide()
                    .Opacity = 1
                End With
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Pre-initializing Library Form: {ex}")
            End Try

            ' 3. System Events & Screen Saver Monitoring
            Try
                TimerScreenSaverWatcher.Interval = 1000
                TimerScreenSaverWatcher.Start()
                AddHandler Microsoft.Win32.SystemEvents.SessionSwitch, AddressOf SessionSwitchHandler
                WatcherWorkTimer.AutoReset = False
                SetWatchers()
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Setting Up System/Watcher Handlers: {ex}")
            End Try

            ' 4. System Volume & Audio Endpoint Monitoring (MMDevice Guard)
            Try
                Dim dev As New MMDeviceEnumerator()
                _audioEndpoint = dev.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
                StartSystemVolumeMonitor()
                AddHandler SystemVolumeChanged, AddressOf OnSystemVolumeChanged
                AddHandler SystemMuteChanged, AddressOf OnSystemMuteChanged
            Catch ex As Exception
                Skye.Common.Log.Write($"Audio Endpoint Monitor Initialization Error (No active playback device?): {ex.Message}")
            End Try

            ' 5. Companion Server Listener
            Try
                CompanionControlServer = New CompanionControlServerClass(FrmPlayer)
                SetCompanionServer()
            Catch ex As Exception
                Skye.Common.Log.Write($"Companion Control Server Failed to Start: {ex}")
            End Try

            ' 6. Speech Recognition Engine Initialization
            Try
                InitializeVoiceEngine()
            Catch ex As Exception
                Skye.Common.Log.Write($"Speech Recognition Engine Initialization Error: {ex}")
            End Try

            ' 7. Close Splash Screen
            Try
                Application.appsplash.CloseSplashWithFade()
            Catch ex As Exception
                ' Fallback if splash is already disposed
                Application.appsplash.CloseSplash()
            End Try

        End Sub
        Friend Sub FinalizeApp()
            Static isShuttingDown As Boolean = False
            If isShuttingDown Then Return
            isShuttingDown = True

            ' Phase 1: CRITICAL DATA PERSISTENCE FIRST
            ' Save history and settings immediately so user data is protected
            Try
                SaveHistory()
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Saving History on Exit: {ex}")
            End Try

            Try
                Settings.Save()
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Saving Settings on Exit: {ex}")
            End Try

            ' Phase 2: PLAYER & COMPONENT CLEANUP
            Try
                FrmPlayer?.WhenClosing()
            Catch ex As Exception
                Skye.Common.Log.Write($"Error During Player Form Cleanup: {ex}")
            End Try

            Try
                SetCompanionServer(True) ' Stop HTTP Listener / Server
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Stopping Companion Server: {ex}")
            End Try

            Try
                UnRegisterHotKeys()
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Unregistering Hotkeys: {ex}")
            End Try

            Try
                SetWatchers(True) ' Stop FileSystemWatchers
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Stopping File Watchers: {ex}")
            End Try

            ' Speech Recognition Cleanup
            Try
                If VoiceAudioIsDucked Then
                    OnVoicePushToTalkActiveChanged(False)
                End If
                ShutdownVoiceEngine()
            Catch ex As Exception
                Skye.Common.Log.Write($"Speech Recognition Engine Closure Error: {ex}")
            End Try
            Debug.Print("Speech Recognition Engine Shutdown Complete")

            ' Cleanup Audio Volume Monitoring
            Try
                RemoveHandler SystemVolumeChanged, AddressOf OnSystemVolumeChanged
                RemoveHandler SystemMuteChanged, AddressOf OnSystemMuteChanged
                If _audioEndpoint IsNot Nothing Then
                    _audioEndpoint.Dispose()
                    _audioEndpoint = Nothing
                End If
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Cleaning Up Audio Endpoint: {ex}")
            End Try

            ' Shutdown Streaming Server
            Try
                If Settings.EnableAudioStreaming Then LiveAudioServer.Stop()
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Stopping Live Audio Streaming Server: {ex}")
            End Try

            ' Phase 3: SAFELY CLOSE ALL OPEN FORMS
            Try
                Dim formsToClose As New List(Of Form)()
                For Each frm As Form In Application.OpenForms
                    If frm IsNot Application.appsplash Then
                        formsToClose.Add(frm)
                    End If
                Next

                For Each frm As Form In formsToClose
                    Try
                        frm.Hide()
                        frm.Close()
                        frm.Dispose()
                    Catch ex As Exception
                        Skye.Common.Log.Write($"Error Closing Form ({frm.Name}): {ex}")
                    End Try
                Next
            Catch ex As Exception
                Skye.Common.Log.Write($"Error Iterating Open Forms: {ex}")
            End Try

            ' Phase 4: TRAY ICON REMOVAL
            Try
                If NIApp IsNot Nothing Then
                    NIApp.Visible = False
                    NIApp.Dispose()
                End If
            Catch ex As Exception
                ' Ignore icon cleanup errors on exit
            End Try

            ' Phase 5: Fonts Cleanup
            Try
                If TipFont IsNot Nothing Then TipFont.Dispose()
                If NowPlayingToastTitleFont IsNot Nothing Then NowPlayingToastTitleFont.Dispose()
                If NowPlayingToastMessageFont IsNot Nothing Then NowPlayingToastMessageFont.Dispose()
                If ToastTitleFont IsNot Nothing Then ToastTitleFont.Dispose()
                If ToastMessageFont IsNot Nothing Then ToastMessageFont.Dispose()
                If PlaylistRegularFont IsNot Nothing Then PlaylistRegularFont.Dispose()
                If PlaylistBoldFont IsNot Nothing Then PlaylistBoldFont.Dispose()
            Catch ex As Exception
                ' Exception swallowed safely during shutdown
            End Try

            Skye.Common.Log.Write(My.Application.Info.ProductName + " Closed")
        End Sub
        Friend Sub ExitApp()
            FinalizeApp()

            ' Ensure main thread exits cleanly
            Application.ApplicationContext.ExitThread()

            ' Force clean process termination if background native threads (LibVLC/CoreAudio) linger
            Environment.Exit(0)
        End Sub
        Friend Sub CheckForUpdatesIfNeeded()
            Dim last = Settings.LastUpdateCheck.Date
            Dim today = Date.Today

            If last = today Then
                ' Already checked today — use cached version
                Exit Sub
            End If

            ' Not checked today — fetch fresh version
            Dim latest = FetchLatestVersion()
            If latest IsNot Nothing Then
                Settings.LatestKnownVersion = latest
                Settings.LastUpdateCheck = DateTime.Now
                Settings.Save()
            End If

        End Sub
        Private Sub SetupExtensionDictionaries()
#Region "Audio Types"
            ExtensionDictionary.Add(".aa", "")
            AudioExtensionDictionary.Add(".aa", "")
            ExtensionDictionary.Add(".aax", "")
            AudioExtensionDictionary.Add(".aax", "")
            ExtensionDictionary.Add(".aac", "")
            AudioExtensionDictionary.Add(".aac", "")
            ExtensionDictionary.Add(".aiff", "")
            AudioExtensionDictionary.Add(".aiff", "")
            ExtensionDictionary.Add(".ape", "")
            AudioExtensionDictionary.Add(".ape", "")
            ExtensionDictionary.Add(".dsf", "")
            AudioExtensionDictionary.Add(".dsf", "")
            ExtensionDictionary.Add(".flac", "FLAC")
            AudioExtensionDictionary.Add(".flac", "FLAC")
            ExtensionDictionary.Add(".m4a", "MP4")
            AudioExtensionDictionary.Add(".m4a", "MP4")
            ExtensionDictionary.Add(".m4b", "MP4")
            AudioExtensionDictionary.Add(".m4b", "MP4")
            ExtensionDictionary.Add(".m4p", "MP4")
            AudioExtensionDictionary.Add(".m4p", "MP4")
            ExtensionDictionary.Add(".mp3", "MP3")
            AudioExtensionDictionary.Add(".mp3", "MP3")
            ExtensionDictionary.Add(".mpc", "")
            AudioExtensionDictionary.Add(".mpc", "")
            ExtensionDictionary.Add(".mpp", "")
            AudioExtensionDictionary.Add(".mpp", "")
            ExtensionDictionary.Add(".ogg", "OGG Audio")
            AudioExtensionDictionary.Add(".ogg", "OGG Audio")
            ExtensionDictionary.Add(".oga", "OGG Audio")
            AudioExtensionDictionary.Add(".oga", "OGG Audio")
            ExtensionDictionary.Add(".wav", "Wave File")
            AudioExtensionDictionary.Add(".wav", "Wave File")
            ExtensionDictionary.Add(".wma", "Windows Media")
            AudioExtensionDictionary.Add(".wma", "Windows Media")
            ExtensionDictionary.Add(".wv", "")
            AudioExtensionDictionary.Add(".wv", "")
            ExtensionDictionary.Add(".webm", "")
            AudioExtensionDictionary.Add(".webm", "")
#End Region
#Region "Video Types"
            ExtensionDictionary.Add(".mkv", "Matroska")
            VideoExtensionDictionary.Add(".mkv", "Matroska")
            ExtensionDictionary.Add(".ogv", "OGG Video")
            VideoExtensionDictionary.Add(".ogv", "OGG Video")
            ExtensionDictionary.Add(".avi", "AVI Video")
            VideoExtensionDictionary.Add(".avi", "AVI Video")
            ExtensionDictionary.Add(".wmv", "Windows Media")
            VideoExtensionDictionary.Add(".wmv", "Windows Media")
            ExtensionDictionary.Add(".asf", "ASF")
            VideoExtensionDictionary.Add(".asf", "ASF")
            ExtensionDictionary.Add(".mp4", "MP4")
            VideoExtensionDictionary.Add(".mp4", "MP4")
            VideoExtensionDictionary.Add(".m4p", "MP4")
            ExtensionDictionary.Add(".m4v", "MP4")
            VideoExtensionDictionary.Add(".m4v", "MP4")
            ExtensionDictionary.Add(".mpeg", "MPEG")
            VideoExtensionDictionary.Add(".mpeg", "MPEG")
            ExtensionDictionary.Add(".mpg", "MPEG")
            VideoExtensionDictionary.Add(".mpg", "MPEG")
            ExtensionDictionary.Add(".mpe", "MPEG")
            VideoExtensionDictionary.Add(".mpe", "MPEG")
            ExtensionDictionary.Add(".mpv", "MPEG")
            VideoExtensionDictionary.Add(".mpv", "MPEG")
            ExtensionDictionary.Add(".m2v", "MPEG")
            VideoExtensionDictionary.Add(".m2v", "MPEG")
            ExtensionDictionary.Add(".flv", "Flash Video")
            VideoExtensionDictionary.Add(".flv", "Flash Video")
#End Region
        End Sub
        Private Sub InitializeNotifyIcon()
            NIApp.Icon = My.Resources.IconSkyeMusicRed
            NIApp.Text = My.Application.Info.Title
            AddHandler NIApp.MouseUp, AddressOf NIApp_MouseUp

            Dim cm As New ContextMenuStrip()
            ThemeMenu(cm)
            cm.Font = New Font("Segoe UI", 12.0!)

            Dim cmi As ToolStripMenuItem
            cmi = New ToolStripMenuItem("About " & My.Application.Info.Title, My.Resources.ImageAbout16) With {.Name = "NIApp_MIAbout"}
            AddHandler cmi.MouseDown, AddressOf NIApp_MIAbout_MouseDown
            cm.Items.Add(cmi)
            cm.Items.Add(New ToolStripSeparator())

            cmi = New ToolStripMenuItem("Player", ResizeImage(My.Resources.ImagePlay, 16)) With {.Name = "NIApp_MIPlayer"}
            AddHandler cmi.MouseDown, AddressOf NIApp_MIPlayer_MouseDown
            cm.Items.Add(cmi)

            cmi = New ToolStripMenuItem("Library", My.Resources.ImageLibrary16) With {.Name = "NIApp_MILibrary"}
            AddHandler cmi.MouseDown, AddressOf NIApp_MILibrary_MouseDown
            cm.Items.Add(cmi)

            cmi = New ToolStripMenuItem("History", My.Resources.ImageHistory) With {.Name = "NIApp_MIHistory"}
            AddHandler cmi.MouseDown, AddressOf NIApp_MIHistory_MouseDown
            cm.Items.Add(cmi)
            cm.Items.Add(New ToolStripSeparator())

            cmi = New ToolStripMenuItem With {.Name = "NIApp_MIPlay"}
            AddHandler cmi.MouseDown, AddressOf NIApp_MIPlay_MouseDown
            cm.Items.Add(cmi)

            cmi = New ToolStripMenuItem("Stop") With {.Name = "NIApp_MIStop"}
            AddHandler cmi.MouseDown, AddressOf NIApp_MIStop_MouseDown
            cm.Items.Add(cmi)

            cmi = New ToolStripMenuItem("Previous") With {.Name = "NIApp_MIPrevious"}
            AddHandler cmi.MouseDown, AddressOf NIApp_MIPrevious_MouseDown
            cm.Items.Add(cmi)

            cmi = New ToolStripMenuItem("Next") With {.Name = "NIApp_MINext"}
            AddHandler cmi.MouseDown, AddressOf NIApp_MINext_MouseDown
            cm.Items.Add(cmi)
            cm.Items.Add(New ToolStripSeparator())

            cmi = New ToolStripMenuItem("Options", My.Resources.ImageSettings16)
            AddHandler cmi.MouseDown, AddressOf NIApp_MISettings_MouseDown
            cm.Items.Add(cmi)

            cmi = New ToolStripMenuItem("Help", My.Resources.ImageHelp16) With {.Name = "NIApp_MIHelp"}
            AddHandler cmi.MouseDown, AddressOf NIApp_MIHelp_MouseDown
            cm.Items.Add(cmi)
            cm.Items.Add(New ToolStripSeparator())

            cmi = New ToolStripMenuItem("Exit " & My.Application.Info.Title, My.Resources.ImageExit)
            AddHandler cmi.MouseDown, AddressOf NIApp_MIExit_MouseDown
            cm.Items.Add(cmi)

            AddHandler cm.Opening, AddressOf NIApp_Opening
            NIApp.ContextMenuStrip = cm
        End Sub
        Private Sub SessionSuspended() 'SessionSuspended is called when the screensaver is activated or the screen is locked.
            If ScreenLocked OrElse ScreenSaverActive Then FrmPlayer.Suspend()
        End Sub
        Friend Sub SetWatchers(Optional forcestop As Boolean = False)

            'Clear existing watchers
            For Each watcher In Watchers
                watcher.EnableRaisingEvents = False
                watcher.Dispose()
                Skye.Common.Log.Write("Watcher Stopped: " & watcher.Path)
                Debug.WriteLine("Watcher Stopped: " & watcher.Path)
            Next
            Watchers.Clear()

            'Set new watchers
            If Settings.WatcherEnabled AndAlso Settings.LibrarySearchFolders.Count > 0 AndAlso Not forcestop Then
                For Each folder In Settings.LibrarySearchFolders
                    Dim watcher As New FileSystemWatcher(folder) With {
                        .IncludeSubdirectories = Settings.LibrarySearchSubFolders,
                        .NotifyFilter = NotifyFilters.FileName Or NotifyFilters.Size Or NotifyFilters.LastWrite}
                    AddHandler watcher.Created, AddressOf Watcher_Created
                    AddHandler watcher.Renamed, AddressOf Watcher_Renamed
                    AddHandler watcher.Deleted, AddressOf Watcher_Deleted
                    AddHandler watcher.Changed, AddressOf Watcher_Changed
                    Watchers.Add(watcher)
                    watcher.EnableRaisingEvents = True
                    Skye.Common.Log.Write("Watching Folder: " & folder)
                    Debug.WriteLine("Watching Folder: " & folder)
                Next
            End If

        End Sub
        Private Sub QueueWatcherWork(path As String)

            SyncLock WatcherWorkList
                If Not WatcherWorkList.Contains(path) Then
                    WatcherWorkList.Add(path)
                End If
            End SyncLock

            WatcherWorkTimer.Stop()
            WatcherWorkTimer.Start()

        End Sub
        Private Sub WatcherDoWork(paths As List(Of String))
            If FrmLibrary.InvokeRequired Then
                FrmLibrary.Invoke(Sub() FrmLibrary.DoWatcherWork(paths))
            Else
                FrmLibrary.DoWatcherWork(paths)
            End If
        End Sub
        Friend Sub SetNIApp()
            If Settings.ShowTrayIcon Then
                NIApp.Visible = True
            Else
                NIApp.Visible = False
            End If
        End Sub
        ''' <summary>
        ''' Enables native background window dragging for the target form.
        ''' Call this in Form_Load.
        ''' </summary>
        Friend Sub EnableFormDragging(targetForm As Form)
            If targetForm Is Nothing OrElse _activeDragFilters.ContainsKey(targetForm) Then Return

            Dim filter As New FormDragFilter(targetForm)
            System.Windows.Forms.Application.AddMessageFilter(filter)
            _activeDragFilters(targetForm) = filter

        End Sub
        ''' <summary>
        ''' Disables background window dragging and cleans up the message filter.
        ''' Call this in Form_Closed or Form_FormClosing.
        ''' </summary>
        Friend Sub DisableFormDragging(targetForm As Form)
            If targetForm Is Nothing OrElse Not _activeDragFilters.ContainsKey(targetForm) Then Return

            Dim filter As FormDragFilter = _activeDragFilters(targetForm)
            System.Windows.Forms.Application.RemoveMessageFilter(filter)
            _activeDragFilters.Remove(targetForm)

        End Sub
        Friend Sub ShowToast(title As String, message As String)
            If Settings.ShowNowPlayingToast Then
                If String.IsNullOrWhiteSpace(title) Then title = My.Application.Info.Title
                Dim toastoptions As New Skye.UI.ToastOptions With {
                    .Title = title,
                    .Message = message,
                    .Duration = 5000,
                    .BackColor = App.CurrentTheme.BackColor,
                    .BorderColor = App.CurrentTheme.ButtonBackColor,
                    .ForeColor = App.CurrentTheme.TextColor,
                    .TitleFont = App.ToastTitleFont,
                    .MessageFont = App.ToastMessageFont,
                    .Location = Skye.UI.ToastLocation.BottomRight,
                    .Icon = My.Resources.IconSkyeMusicRed}
                Skye.UI.Toast.ShowToast(toastoptions)
            End If
        End Sub
        Friend Sub HelperApp1(filenames As List(Of String))
            If filenames IsNot Nothing AndAlso filenames.Count > 0 Then
                ' Filter to only existing files
                Dim existingFiles As New List(Of String)
                For Each filename As String In filenames
                    If IO.File.Exists(filename) Then
                        existingFiles.Add(filename)
                    End If
                Next
                If existingFiles.Count > 0 Then
                    ' Build arguments with quoted file paths
                    Dim args As String = String.Join(" ", existingFiles.Select(Function(f) """" + f + """"))
                    Dim pInfo As New ProcessStartInfo With {
                        .UseShellExecute = False,
                        .FileName = Settings.HelperApp1Path,
                        .Arguments = args}
                    Try
                        Diagnostics.Process.Start(pInfo)
                        Dim fileList As String = If(existingFiles.Count = 1, existingFiles(0), existingFiles.Count.ToString + " files")
                        Skye.Common.Log.Write(Settings.HelperApp1Name + " Opened (" + fileList + ")")
                    Catch ex As Exception
                        Skye.Common.Log.Write("Cannot Open " + Settings.HelperApp1Name + " (" + pInfo.FileName + " " + pInfo.Arguments + ")" + vbCr + ex.Message)
                    End Try
                End If
            End If
        End Sub
        Friend Sub HelperApp2(filenames As List(Of String))
            If filenames IsNot Nothing AndAlso filenames.Count > 0 Then
                ' Filter to only existing files
                Dim existingFiles As New List(Of String)
                For Each filename As String In filenames
                    If IO.File.Exists(filename) Then
                        existingFiles.Add(filename)
                    End If
                Next
                If existingFiles.Count > 0 Then
                    ' Build arguments with quoted file paths
                    Dim args As String = String.Join(" ", existingFiles.Select(Function(f) """" + f + """"))
                    Dim pInfo As New Diagnostics.ProcessStartInfo With {
                        .UseShellExecute = False,
                        .FileName = Settings.HelperApp2Path,
                        .Arguments = args}
                    Try
                        Diagnostics.Process.Start(pInfo)
                        Dim fileList As String = If(existingFiles.Count = 1, existingFiles(0), existingFiles.Count.ToString + " files")
                        Skye.Common.Log.Write(Settings.HelperApp2Name + " Opened (" + fileList + ")")
                    Catch ex As Exception
                        Skye.Common.Log.Write("Cannot Open " + Settings.HelperApp2Name + " (" + pInfo.FileName + " " + pInfo.Arguments + ")" + vbCr + ex.Message)
                    End Try
                End If
            End If
        End Sub
        Friend Sub OpenFileLocation(filename As String)
            Dim psi As New ProcessStartInfo("EXPLORER.EXE") With {
                .Arguments = "/SELECT," + """" + filename + """"}
            Try
                Process.Start(psi)
                Skye.Common.Log.Write("File Location Opened (" + filename + ")")
            Catch ex As Exception
                Skye.Common.Log.Write("Error Opening File Location (" + filename + ")" + vbCr + ex.Message)
            End Try
        End Sub
        Friend Sub PlayWithWindows(filename As String)
            If filename IsNot String.Empty Then
                If IO.File.Exists(filename) Then
                    Dim pInfo As New ProcessStartInfo With {
                        .UseShellExecute = True,
                        .FileName = filename}
                    Try
                        Diagnostics.Process.Start(pInfo)
                        Skye.Common.Log.Write("Played In Windows (" + filename + ")")
                    Catch ex As Exception
                        Skye.Common.Log.Write("Cannot Play In Windows (" + pInfo.FileName + ")" + vbCr + ex.Message)
                    End Try
                End If
            End If
        End Sub
        Friend Function IsUrl(input As String) As Boolean
            If String.IsNullOrWhiteSpace(input) Then Return False

            Dim uriResult As Uri = Nothing
            If Uri.TryCreate(input, UriKind.Absolute, uriResult) Then
                Return uriResult.Scheme = Uri.UriSchemeHttp OrElse uriResult.Scheme = Uri.UriSchemeHttps
            End If

            Return False
        End Function
        Friend Function GenerateEllipsis(ByRef g As Graphics, s As String, f As System.Drawing.Font, width As Integer) As String
            Dim ellipsistext As String = s
            If width >= 0 Then
                Do While g.MeasureString(ellipsistext, f).Width > width
                    ellipsistext = ellipsistext.Substring(0, ellipsistext.Length - 1)
                Loop
            End If
            If ellipsistext = s Then
                Return s
            Else
                If ellipsistext.Length <= 2 Then
                    Return "..."
                Else
                    Return ellipsistext.Substring(0, ellipsistext.Length - 2) + "..."
                End If
            End If
        End Function
        Friend Function GetSimpleVersion() As String
            GetSimpleVersion = My.Application.Info.Version.Major.ToString & "." & My.Application.Info.Version.Minor.ToString
        End Function
        Friend Function GetFullVersion() As String
            GetFullVersion = My.Application.Info.Version.Major.ToString & "." & My.Application.Info.Version.Minor.ToString & "." & My.Application.Info.Version.Build.ToString
        End Function
        Private Function FetchLatestVersion() As String
            Try
                Using client As New Net.Http.HttpClient()
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("SkyeMusic")
                    Dim versionText As String = client.GetStringAsync("https://raw.githubusercontent.com/yodeskye/SkyeMusic/master/publishedversion.txt").Result
                    Debug.Print("Fetched Latest Version: " & versionText.Trim())
                    Return versionText.Trim()
                End Using
            Catch
                Return Nothing
            End Try
        End Function
        Friend Function IsNewerVersion(latest As String) As Boolean
            Try
                Dim vCurrent As New Version(GetFullVersion())
                Dim vLatest As New Version(latest)
                Debug.Print("Comparing Versions: Current=" & vCurrent.ToString() & " Latest=" & vLatest.ToString())
                Return vLatest > vCurrent
            Catch
                Return False
            End Try
        End Function
        Friend Sub HookTSItemsForCMTooltip(ts As ToolStrip, tip As ToolTipEX)
            For Each item As ToolStripItem In ts.Items
                AddHandler item.MouseEnter,
                    Sub(sender, e)
                        Dim it = CType(sender, ToolStripItem)
                        If String.IsNullOrWhiteSpace(it.ToolTipText) Then Exit Sub

                        ' Delay one UI tick so ToolStrip finishes layout
                        ts.BeginInvoke(Sub()
                                           ShowTSItemTooltip(ts, it, tip)
                                       End Sub)
                    End Sub
                AddHandler item.MouseLeave,
                    Sub(sender, e)
                        tip.HideTooltip()
                    End Sub
            Next
        End Sub
        Private Sub ShowTSItemTooltip(ts As ToolStrip, it As ToolStripItem, tip As ToolTipEX)

            ' Get item bounds in screen coordinates
            Dim itemScreenRect As New Rectangle(ts.PointToScreen(it.Bounds.Location), it.Bounds.Size)

            ' Measure tooltip size
            Dim textSize As Size = TextRenderer.MeasureText(it.ToolTipText, tip.Font)
            Dim tipWidth As Integer = textSize.Width + tip.TextPadding * 2
            Dim tipHeight As Integer = textSize.Height + tip.TextPadding * 2

            ' Default: show to the right of the item
            Dim pos As New Point(itemScreenRect.Right + 1, itemScreenRect.Top + (itemScreenRect.Height - tipHeight) \ 2 - 1)

            ' Clamp horizontally using working area
            Dim wa As Rectangle = Screen.FromPoint(pos).WorkingArea
            If pos.X + tipWidth > wa.Right Then
                pos.X = itemScreenRect.Left - tipWidth
            End If

            tip.ShowTooltipAt(pos, it.ToolTipText)
        End Sub
        Public Function TintIcon(baseIcon As Image, color As Color) As Image
            If baseIcon Is Nothing Then Return Nothing
            Dim bmp As New Bitmap(baseIcon.Width, baseIcon.Height)

            Using g = Graphics.FromImage(bmp)
                g.Clear(Color.Transparent)
                Dim cm As New Imaging.ColorMatrix(New Single()() {
                    New Single() {0, 0, 0, 0, 0},
                    New Single() {0, 0, 0, 0, 0},
                    New Single() {0, 0, 0, 0, 0},
                    New Single() {0, 0, 0, 1, 0},
                    New Single() {color.R / 255.0F, color.G / 255.0F, color.B / 255.0F, 0, 1}
                })
                Using ia As New Imaging.ImageAttributes()
                    ia.SetColorMatrix(cm)
                    g.DrawImage(baseIcon, New Rectangle(0, 0, baseIcon.Width, baseIcon.Height), 0, 0, baseIcon.Width, baseIcon.Height, GraphicsUnit.Pixel, ia)
                End Using
            End Using

            Return bmp
        End Function
        Friend Function ResizeImage(src As Image, size As Integer) As Image
            If src Is Nothing Then Return Nothing
            Dim bmp As New Bitmap(size, size)
            bmp.SetResolution(src.HorizontalResolution, src.VerticalResolution)
            Using g = Graphics.FromImage(bmp)
                g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
                g.PixelOffsetMode = Drawing2D.PixelOffsetMode.HighQuality
                g.DrawImage(src, New Rectangle(0, 0, size, size))
            End Using
            Return bmp
        End Function
        Private Function CanScrobbleListenBrainz() As Boolean
            Return Settings.ScrobbleEnabled AndAlso Settings.ScrobbleListenBrainzEnabled AndAlso Not String.IsNullOrWhiteSpace(Settings.ScrobbleListenBrainzToken)
        End Function

        ' Forms
        Friend Sub SetMiniPlayer()
            If FrmMiniPlayer Is Nothing OrElse FrmMiniPlayer.IsDisposed Then

                ' ENTER MINI MODE
                PlayerIsMiniMode = True
                Settings.VisualizerMiniMode = True

                ' Hide main player completely
                'FrmPlayer.Visible = False
                FrmPlayer.MinimizeToTray()

                ' Create and show mini player
                FrmMiniPlayer = New PlayerMini()
                FrmMiniPlayer.Show()
                FrmMiniPlayer.Activate()

                FrmPlayer.LyricsOff()
                FrmPlayer.ShowMedia()

            Else

                ' EXIT MINI MODE
                PlayerIsMiniMode = False
                Settings.VisualizerMiniMode = False

                ' Close mini player
                FrmMiniPlayer.Close()
                FrmMiniPlayer = Nothing

                ' Restore main player
                'FrmPlayer.Visible = True
                FrmPlayer.RestoreFromTray()

                FrmPlayer.ShowMedia()

            End If
        End Sub
        Friend Sub ShowLibrary()
            If FrmLibrary.WindowState = FormWindowState.Minimized Then
                FrmLibrary.WindowState = FormWindowState.Normal
            ElseIf FrmLibrary.Visible Then
                FrmLibrary.BringToFront()
            Else
                FrmLibrary.Show()
            End If
        End Sub
        Friend Sub ShowDirectory()
            If FrmDirectory Is Nothing OrElse FrmDirectory.IsDisposed Then
                FrmDirectory = New Directory
                FrmDirectory.Show()
            Else
                If FrmDirectory.WindowState = FormWindowState.Minimized Then
                    FrmDirectory.WindowState = FormWindowState.Normal
                ElseIf FrmDirectory.Visible Then
                    FrmDirectory.BringToFront()
                Else
                    FrmDirectory.Show()
                End If
            End If
        End Sub
        Friend Sub ShowHistory()
            If FrmHistory Is Nothing OrElse FrmHistory.IsDisposed Then
                FrmHistory = New History
                FrmHistory.Show()
            Else
                If FrmHistory.WindowState = FormWindowState.Minimized Then
                    FrmHistory.WindowState = FormWindowState.Normal
                ElseIf FrmHistory.Visible Then
                    FrmHistory.BringToFront()
                Else
                    FrmHistory.Show()
                End If
            End If
        End Sub
        Friend Sub ShowCompanionClients()
            If FrmCompanionClients Is Nothing OrElse FrmCompanionClients.IsDisposed Then
                FrmCompanionClients = New CompanionClients
                Dim newX As Integer = FrmPlayer.Left + (FrmPlayer.Width - FrmCompanionClients.Width) \ 2
                Dim newY As Integer = FrmPlayer.Top + (FrmPlayer.Height - FrmCompanionClients.Height) \ 2
                FrmCompanionClients.Location = New Point(newX, newY)
                FrmCompanionClients.Show()
            Else
                If FrmCompanionClients.WindowState = FormWindowState.Minimized Then
                    FrmCompanionClients.WindowState = FormWindowState.Normal
                ElseIf FrmCompanionClients.Visible Then
                    FrmCompanionClients.BringToFront()
                Else
                    FrmCompanionClients.Show()
                End If
            End If
        End Sub
        Friend Sub ShowOptions(Optional showcenterscreen As Boolean = False)
            If FrmOptions Is Nothing OrElse FrmOptions.IsDisposed Then
                FrmOptions = New Options
                If showcenterscreen Then
                    FrmOptions.StartPosition = FormStartPosition.CenterScreen
                Else
                    FrmOptions.StartPosition = FormStartPosition.CenterParent
                End If
                FrmOptions.ShowDialog()
            Else
                If FrmOptions.Visible Then
                    FrmOptions.BringToFront()
                Else
                    If showcenterscreen Then
                        FrmOptions.StartPosition = FormStartPosition.CenterScreen
                    Else
                        FrmOptions.StartPosition = FormStartPosition.CenterParent
                    End If
                    FrmOptions.ShowDialog()
                End If
            End If
        End Sub
        Friend Sub ShowHelp()
            If FrmHelp Is Nothing OrElse FrmHelp.IsDisposed Then
                FrmHelp = New Help
            End If
            If FrmHelp.Visible Then
                FrmHelp.BringToFront()
            Else
                FrmHelp.Show()
            End If
        End Sub
        Friend Sub ShowLog(Optional refresh As Boolean = False)
            If refresh AndAlso FrmLog IsNot Nothing Then
                FrmLog.BringToFront()
                FrmLog.Focus()
                FrmLog.LogViewer.RefreshContent()
            Else
                FrmLog = New Log
                FrmLog.Show()
            End If
            FrmLog.LBLLogInfo.Text = Skye.Common.Log.LogFilePath
            FrmLog.LBLLogInfo.Text += " (" + Skye.Common.Log.LineCount.ToString + IIf(Skye.Common.Log.LineCount = 1, " Line", " Lines").ToString + ")"
            If Skye.Common.Log.LineCount > 0 Then
                FrmLog.BTNDeleteLog.Visible = True
            Else
                FrmLog.BTNDeleteLog.Visible = False
            End If
            FrmLog.BTNOK.Select()
        End Sub
        Friend Sub DeleteLog()
            Skye.Common.Log.Clear()
            ShowLog(True)
        End Sub
        Friend Sub ShowAbout(Optional showcentered As Boolean = False)
            If FrmAbout Is Nothing OrElse FrmAbout.IsDisposed Then
                FrmAbout = New About
            End If
            If FrmAbout.Visible Then
                FrmAbout.BringToFront()
            Else
                If showcentered Then
                    FrmAbout.StartPosition = FormStartPosition.CenterScreen
                Else
                    FrmAbout.StartPosition = FormStartPosition.CenterParent
                End If
                FrmAbout.ShowDialog()
            End If
        End Sub
        Friend Sub ShowChangeLog(Optional showcentered As Boolean = False)
            If FrmChangeLog Is Nothing OrElse FrmChangeLog.IsDisposed Then
                FrmChangeLog = New ChangeLog
            End If
            If FrmChangeLog.Visible Then
                FrmChangeLog.BringToFront()
            Else
                If showcentered Then
                    FrmChangeLog.StartPosition = FormStartPosition.CenterScreen
                Else
                    FrmChangeLog.StartPosition = FormStartPosition.CenterParent
                End If
                FrmChangeLog.ShowDialog()
            End If
        End Sub
        Friend Sub ShowDevTools()
            If FrmDevTools Is Nothing OrElse FrmDevTools.IsDisposed Then
                FrmDevTools = New DevTools
                FrmDevTools.Show()
            Else
                If FrmDevTools.WindowState = FormWindowState.Minimized Then
                    FrmDevTools.WindowState = FormWindowState.Normal
                ElseIf FrmDevTools.Visible Then
                    FrmDevTools.BringToFront()
                Else
                    FrmDevTools.Show()
                End If
            End If
        End Sub

        ' Theming
        Friend Function GetAccentColor() As Color
            Dim c As Color
            Dim regkey As RegistryKey
            Dim regvalue As Integer
            regkey = Registry.CurrentUser.OpenSubKey("Software\Microsoft\Windows\DWM")
            regvalue = CInt(regkey.GetValue("AccentColor"))
            If regvalue = Nothing Then
                c = App.CurrentTheme.BackColor
            Else
                c = Color.FromArgb(255, Skye.WinAPI.GetRValue(regvalue), Skye.WinAPI.GetGValue(regvalue), Skye.WinAPI.GetBValue(regvalue))
            End If
            regkey.Close()
            regkey.Dispose()
            GetAccentColor = c

            '
            'API Method
            'Dim params As WinAPI.DWMCOLORIZATIONPARAMS
            'WinAPI.DwmGetColorizationParameters(params)
            'c = Color.FromArgb(255, App.GetRValue(params.ColorizationColor), App.GetGValue(params.ColorizationColor), App.GetBValue(params.ColorizationColor))
            '

        End Function
        Friend Function GetCurrentThemeProperties() As ThemeProperties
            Select Case Settings.Theme
                Case Themes.BlueAccent
                    Return BlueAccentTheme
                Case Themes.PinkAccent
                    Return PinkAccentTheme
                Case Themes.EmeraldAccent
                    Return EmeraldAccentTheme
                Case Themes.VioletAccent
                    Return VioletAccentTheme
                Case Themes.AmberAccent
                    Return AmberAccentTheme
                Case Themes.TealAccent
                    Return TealAccentTheme
                Case Themes.HighContrast
                    Return HighContrastTheme
                Case Themes.Light
                    Return LightTheme
                Case Themes.Dark
                    Return DarkTheme
                Case Themes.DarkPink
                    Return DarkPinkTheme
                Case Themes.Blossom
                    Return BlossomTheme
                Case Themes.CrimsonEmber
                    Return CrimsonEmberTheme
                Case Themes.MidnightBlue
                    Return MidnightBlueTheme
                Case Themes.ForestGreen
                    Return ForestGreenTheme
                Case Themes.SolarGold
                    Return SolarGoldTheme
                Case Themes.Amethyst
                    Return AmethystTheme
                Case Themes.Glacier
                    Return GlacierTheme
                Case Else
                    Return CrimsonEmberTheme
            End Select
        End Function
        Friend Sub ThemeMenu(cm As ToolStrip)
            cm.Renderer = New SkyeMenuRenderer(
                back:=CurrentTheme.BackColor,
                hover:=CurrentTheme.HoverColor,
                border:=CurrentTheme.ButtonBackColor,
                text:=CurrentTheme.TextColor,
                separator:=Color.FromArgb(80, 80, 80)
                )
            cm.SuspendLayout()
            cm.PerformLayout()
            cm.ResumeLayout(True)
            cm.Invalidate()
        End Sub
        Friend Sub ReThemeTrayMenu()
            If Settings.ShowTrayIcon Then ThemeMenu(NIApp.ContextMenuStrip)
        End Sub

        ' HotKeys
        Friend Sub GenerateHotKeyList()
            HotKeys.Clear()
            HotKeys.Add(HotKeyPlay)
            HotKeys.Add(HotKeyStop)
            HotKeys.Add(HotKeyNext)
            HotKeys.Add(HotKeyPrevious)
            HotKeys.Add(Settings.HotKeyVoicePushToTalk)
        End Sub
        Friend Sub RegisterHotKeys()
            Dim status As Boolean
            For Each key As HotKey In HotKeys
                If Not key.Key = Keys.None Then
                    status = Skye.WinAPI.RegisterHotKey(FrmPlayer.Handle, key.WinID, key.KeyMod, key.KeyCode)
                    'Debug.Print("HotKey '" + key.Description + " (" + key.WinID.ToString + ") (" + key.Key.ToString + ") (" + key.KeyCode.ToString + " mod " + key.KeyMod.ToString + ")' " + IIf(status, "Successfully Registered", "Failed To Register").ToString)
                    Skye.Common.Log.Write("HotKey '" + key.Description + " (" + key.WinID.ToString + ") (" + key.Key.ToString + ") (" + key.KeyCode.ToString + " mod " + key.KeyMod.ToString + ")' " + IIf(status, "Successfully Registered", "Failed To Register").ToString)
                End If
            Next
        End Sub
        Friend Sub UnRegisterHotKeys()
            Dim status As Boolean
            For Each key As HotKey In HotKeys
                If Not key.Key = Keys.None Then
                    status = Skye.WinAPI.UnregisterHotKey(FrmPlayer.Handle, key.WinID)
                    'Debug.Print("HotKey '" + key.Description + " (" + key.WinID.ToString + ")' " + IIf(status, "Successfully UNRegistered", "Failed To UNRegister").ToString)
                    Skye.Common.Log.Write("HotKey '" + key.Description + " (" + key.WinID.ToString + ")' " + IIf(status, "Successfully UNRegistered", "Failed To UNRegister").ToString)
                End If
            Next
        End Sub
        Friend Sub PerformHotKeyAction(hotkey As Integer)
            Select Case hotkey
                Case HotKeyPlay.WinID
                    FrmPlayer.TogglePlay()
                Case HotKeyStop.WinID
                    FrmPlayer.UserStopPlay()
                Case HotKeyNext.WinID
                    FrmPlayer.PlayNext()
                Case HotKeyPrevious.WinID
                    FrmPlayer.PlayPrevious()
                Case Settings.HotKeyVoicePushToTalk.WinID
                    If Settings.EnableVoiceCommands AndAlso Settings.VoicePushToTalk Then
                        VoicePushToTalkActive = True
                    End If
            End Select
        End Sub

        ' Playlist
        Private Function FormatPlaylistTitleCore(filePath As String) As String 'Core routine: all formatting logic lives here
            FormatPlaylistTitleCore = String.Empty
            Dim tlfile As TagLib.File = Nothing
            If Settings.PlaylistTitleFormat <> App.PlaylistTitleFormats.UseFilename Then
                Try
                    tlfile = TagLib.File.Create(filePath)
                Catch ex As Exception
                    Skye.Common.Log.Write("TagLib Error while Formatting Playlist Title, Cannot read from file: " + filePath + Chr(13) + ex.Message)
                    tlfile = Nothing
                End Try
            End If
            If tlfile Is Nothing Then
                FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
            Else
                Select Case Settings.PlaylistTitleFormat
                    Case App.PlaylistTitleFormats.Song
                        If tlfile.Tag.Title = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Title
                            End If
                        End If
                    Case App.PlaylistTitleFormats.SongGenre
                        If tlfile.Tag.Title = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Title
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.SongArtist
                        If tlfile.Tag.Title = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Title
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.SongArtistAlbum
                        If tlfile.Tag.Title = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Title
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.SongAlbumArtist
                        If tlfile.Tag.Title = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Title
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.SongArtistGenre
                        If tlfile.Tag.Title = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Title
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.SongGenreArtist
                        If tlfile.Tag.Title = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Title
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.SongArtistAlbumGenre
                        If tlfile.Tag.Title = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Title
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.SongAlbumArtistGenre
                        If tlfile.Tag.Title = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Title
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.SongGenreArtistAlbum
                        If tlfile.Tag.Title = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Title
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.ArtistSong
                        If tlfile.Tag.FirstPerformer = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.ArtistSongAlbum
                        If tlfile.Tag.FirstPerformer = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.ArtistAlbumSong
                        If tlfile.Tag.FirstPerformer = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.ArtistGenreSong
                        If tlfile.Tag.FirstPerformer = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.ArtistSongGenre
                        If tlfile.Tag.FirstPerformer = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.ArtistSongAlbumGenre
                        If tlfile.Tag.FirstPerformer = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.ArtistGenreSongAlbum
                        If tlfile.Tag.FirstPerformer = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.AlbumSongArtist
                        If tlfile.Tag.Album = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Album
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.AlbumArtistSong
                        If tlfile.Tag.Album = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Album
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.AlbumGenreSongArtist
                        If tlfile.Tag.Album = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Album
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.AlbumGenreArtistSong
                        If tlfile.Tag.Album = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Album
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.AlbumSongArtistGenre
                        If tlfile.Tag.Album = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Album
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.AlbumArtistSongGenre
                        If tlfile.Tag.Album = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.Album
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.FirstGenre = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.GenreSong
                        If tlfile.Tag.FirstGenre = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.GenreSongArtist
                        If tlfile.Tag.FirstGenre = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.GenreArtistSong
                        If tlfile.Tag.FirstGenre = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.GenreAlbumSongArtist
                        If tlfile.Tag.FirstGenre = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.GenreAlbumArtistSong
                        If tlfile.Tag.FirstGenre = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.GenreSongArtistAlbum
                        If tlfile.Tag.FirstGenre = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                        End If
                    Case App.PlaylistTitleFormats.GenreSongAlbumArtist
                        If tlfile.Tag.FirstGenre = String.Empty Then
                            FormatPlaylistTitleCore = IO.Path.GetFileNameWithoutExtension(filePath)
                        Else
                            If Settings.PlaylistTitleRemoveSpaces Then
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre.Replace(" ", "")
                            Else
                                FormatPlaylistTitleCore += tlfile.Tag.FirstGenre
                            End If
                            If Not tlfile.Tag.Title = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Title.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Title
                                End If
                            End If
                            If Not tlfile.Tag.Album = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.Album.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.Album
                                End If
                            End If
                            If Not tlfile.Tag.FirstPerformer = String.Empty Then
                                FormatPlaylistTitleCore += Settings.PlaylistTitleSeparator
                                If Settings.PlaylistTitleRemoveSpaces Then
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer.Replace(" ", "")
                                Else
                                    FormatPlaylistTitleCore += tlfile.Tag.FirstPerformer
                                End If
                            End If
                        End If
                End Select
            End If
            If App.VideoExtensionDictionary.ContainsKey(Path.GetExtension(filePath)) Then
                FormatPlaylistTitleCore += Settings.PlaylistVideoIdentifier
            End If
        End Function
        ''' <summary>
        ''' Called from Library with a ListViewItem
        ''' </summary>
        ''' <param name="item">Library listview item type</param>
        ''' <returns></returns>
        Friend Function FormatPlaylistTitle(item As ListViewItem) As String
            Return FormatPlaylistTitleCore(item.SubItems(FrmLibrary.LVLibrary.Columns("FilePath").Index).Text)
        End Function
        ''' <summary>
        ''' Called from Player with a raw filename
        ''' </summary>
        ''' <param name="filename">File Path of the target song.</param>
        ''' <returns></returns>
        Friend Function FormatPlaylistTitle(filename As String) As String
            Return FormatPlaylistTitleCore(filename)
        End Function
        Friend Sub EnsureVisibleCentered(lv As ListView, index As Integer)
            If index < 0 OrElse index >= lv.Items.Count Then Exit Sub
            If lv.View <> View.Details AndAlso lv.View <> View.List Then Exit Sub

            ' Height of one item
            Dim itemHeight As Integer = lv.GetItemRect(index).Height
            ' How many items fit in the visible area?
            Dim visibleCount As Integer = lv.ClientSize.Height \ itemHeight
            ' Target top index so the item ends up centered
            Dim targetTop As Integer = index - (visibleCount \ 2)
            If targetTop < 0 Then targetTop = 0

            lv.BeginUpdate()
            Try
                lv.TopItem = lv.Items(targetTop)
            Catch
            End Try
            lv.EndUpdate()
        End Sub
        Friend Function GetPlaylistPath(playlistName As String) As String
            Dim devSuffix As String = ""
#If DEBUG Then
            devSuffix = "DEV"
#End If
            ' Special rule for your legacy default file name
            If playlistName.Equals("Default", StringComparison.OrdinalIgnoreCase) Then
                Return Path.Combine(App.UserPath, $"{My.Application.Info.ProductName}Playlist{devSuffix}.xml")
            End If
            ' Standard rule for any custom user playlist names
            Dim safeName As String = String.Join("_", playlistName.Split(Path.GetInvalidFileNameChars()))
            Return Path.Combine(App.UserPath, $"{My.Application.Info.ProductName}Playlist{devSuffix}_{safeName}.xml")
        End Function

        ' History Methods
        Private Sub LoadHistory()
            If My.Computer.FileSystem.FileExists(HistoryPath) Then
                Dim starttime As TimeSpan = My.Computer.Clock.LocalTime.TimeOfDay

                'Try new wrapper format first
                Dim wrapperReader As New System.Xml.Serialization.XmlSerializer(GetType(HistoryData))
                Using file As New IO.FileStream(App.HistoryPath, IO.FileMode.Open)
                    Try
                        Dim data As HistoryData = DirectCast(wrapperReader.Deserialize(file), HistoryData)
                        Select Case data.SchemaVersion
                            Case 1
                                History = If(data.History, New List(Of Song))
                                HistoryTotalPlayedSongs = data.TotalPlayedSongs

                                ' 🔑 Conversion step: map old flags into SourceType
                                For Each s In History
                                    If s.IsStream OrElse (s.Path IsNot Nothing AndAlso s.Path.StartsWith("http", StringComparison.OrdinalIgnoreCase)) Then
                                        s.SourceType = MediaSourceTypes.Stream
                                    Else
                                        s.SourceType = MediaSourceTypes.File
                                    End If
                                Next

                                '' bump schema version so it won’t run again
                                'data.SchemaVersion = 2
                            Case 2
                                History = If(data.History, New List(Of Song))
                                HistoryTotalPlayedSongs = data.TotalPlayedSongs
                            Case Else
                                History = If(data.History, New List(Of Song))
                                HistoryTotalPlayedSongs = data.TotalPlayedSongs
                                Skye.Common.Log.Write("Loaded Schema version " & data.SchemaVersion & " (Unknown, Using defaults For New fields)")
                        End Select
                        Skye.Common.Log.Write("History Loaded (Schema v" & data.SchemaVersion & ") (" & Skye.Common.GenerateLogTime(starttime, My.Computer.Clock.LocalTime.TimeOfDay, True) & ")")
                        Exit Sub
                    Catch
                        'Fall back to old format (just a List(Of Song))
                    End Try
                End Using

                'Old format fallback
                Dim listReader As New System.Xml.Serialization.XmlSerializer(GetType(List(Of Song)))
                Using file As New IO.FileStream(App.HistoryPath, IO.FileMode.Open)
                    Try
                        History = DirectCast(listReader.Deserialize(file), List(Of Song))
                        HistoryTotalPlayedSongs = 0
                        Skye.Common.Log.Write("History Loaded (Legacy Format) (" &
                               Skye.Common.GenerateLogTime(starttime, My.Computer.Clock.LocalTime.TimeOfDay, True) & ")")
                    Catch
                        History = New List(Of Song)
                        HistoryTotalPlayedSongs = 0
                        Skye.Common.Log.Write("History Not Loaded: File not valid (" & HistoryPath & ")")
                    End Try
                End Using

            Else
                Skye.Common.Log.Write("History Not Loaded: File does not exist")
                History = New List(Of Song)
                HistoryTotalPlayedSongs = 0
            End If
        End Sub
        Friend Sub SaveHistory()
            If History Is Nothing OrElse History.Count = 0 Then
                If My.Computer.FileSystem.FileExists(HistoryPath) Then
                    My.Computer.FileSystem.DeleteFile(HistoryPath)
                End If
            Else
                Dim starttime As TimeSpan = My.Computer.Clock.LocalTime.TimeOfDay
                Dim writer As New System.Xml.Serialization.XmlSerializer(GetType(HistoryData))

                If Not My.Computer.FileSystem.DirectoryExists(App.UserPath) Then
                    My.Computer.FileSystem.CreateDirectory(App.UserPath)
                End If

                Dim data As New HistoryData With {.SchemaVersion = 2, .History = History, .TotalPlayedSongs = HistoryTotalPlayedSongs}

                Using file As New System.IO.StreamWriter(HistoryPath)
                    writer.Serialize(file, data)
                End Using

                Debug.Print("History Saved")
                Skye.Common.Log.Write("History Saved (" & Skye.Common.GenerateLogTime(starttime, My.Computer.Clock.LocalTime.TimeOfDay, True) & ")")
            End If
        End Sub
        Friend Sub AddToHistoryFromPlaylist(songorstream As String, Optional stream As Boolean = False)
            'Check if in the history already
            Dim existingindex As Integer = History.FindIndex(Function(p) p.Path.Equals(songorstream, StringComparison.OrdinalIgnoreCase))
            If existingindex < 0 Then
                'If not in the history, add it
                Dim newsong As New Song With {
                    .Path = songorstream,
                    .InLibrary = False,
                    .PlayCount = 0,
                    .Added = DateTime.Now,
                    .FirstPlayed = Nothing,
                    .LastPlayed = Nothing,
                    .Rating = 0}
                If stream Then
                    newsong.SourceType = MediaSourceTypes.Stream
                Else
                    newsong.SourceType = MediaSourceTypes.File
                End If
                History.Add(newsong)
                HistoryChanged = True
                Debug.Print("Added " + songorstream + " to history")
            End If
        End Sub
        Friend Sub AddToHistoryFromLibrary(songorstream As String)
            'Check if in the history already
            Dim existingindex As Integer = History.FindIndex(Function(p) p.Path.Equals(songorstream, StringComparison.OrdinalIgnoreCase))
            If existingindex >= 0 Then
                'If it is in the history, update the InLibrary flag if necessary
                If Not History(existingindex).InLibrary Then
                    Dim existingsong As Song = History(existingindex)
                    existingsong.InLibrary = True
                    History(existingindex) = existingsong
                    'Debug.Print("Updated InLibrary flag for " + songorstream)
                End If
            Else
                'If not in the history, add it with InLibrary flag set to True
                Dim newsong As New Song With {
                    .Path = songorstream,
                    .InLibrary = True,
                    .SourceType = MediaSourceTypes.File,
                    .PlayCount = 0,
                    .Added = DateTime.Now,
                    .FirstPlayed = Nothing,
                    .LastPlayed = Nothing,
                    .Rating = 0}
                History.Add(newsong)
                Debug.Print("Added " + songorstream + " to history with InLibrary flag set")
            End If
            HistoryChanged = True
        End Sub
        Friend Sub ClearHistoryInLibraryFlag()
            If History.Count > 0 Then
                'Clear the InLibrary flag for all songs in the history
                For index As Integer = 0 To History.Count - 1
                    If History(index).InLibrary Then
                        Dim song As Song = History(index)
                        song.InLibrary = False
                        History(index) = song
                    End If
                Next
                Debug.Print("Cleared History InLibrary Flag")
            End If
        End Sub
        Friend Sub PruneHistory()
            Debug.Print("Pruning History..." + History.Count.ToString + " total history items...")

            'Find songs with invalid file types
            Dim invalidfiletypelist As Collections.Generic.List(Of Song) = History.FindAll(Function(p) Not ExtensionDictionary.ContainsKey(IO.Path.GetExtension(p.Path).ToLower()) AndAlso Not p.SourceType = MediaSourceTypes.Stream)
            Debug.Print("Pruning History InvalidsOnly..." + invalidfiletypelist.Count.ToString + " items found so far...")
            For Each s As Song In invalidfiletypelist
                History.Remove(s)
            Next

            'Find songs that are not in the library and don't exist
            Dim prunelist As Collections.Generic.List(Of Song) = History.FindAll(Function(p) Not p.InLibrary AndAlso Not My.Computer.FileSystem.FileExists(p.Path))
            Debug.Print("Pruning History..." + prunelist.Count.ToString + " items found so far...")

            'Find streams that are not in the playlist
            Dim streamlist As Collections.Generic.List(Of Song) = prunelist.FindAll(Function(p) p.SourceType = MediaSourceTypes.Stream)
            Debug.Print("Pruning Streams..." + streamlist.Count.ToString + " streams found so far...")
            For Each s As Song In streamlist
                If s.SourceType = MediaSourceTypes.Stream AndAlso FrmPlayer.LVPlaylist.FindItemWithText(s.Path, True, 0) IsNot Nothing Then
                    Debug.Print(s.Path + " found in playlist")
                    prunelist.Remove(s)
                End If
            Next

            'Prune History
            For Each s As Song In prunelist
                History.Remove(s)
            Next
            Debug.Print("History Pruned (" + prunelist.Count.ToString + ")")
            Debug.Print("Pruning History Complete..." + History.Count.ToString + " total history items.")
            Skye.Common.Log.Write("History Pruned (" + prunelist.Count.ToString + ")")
            streamlist = Nothing
            prunelist = Nothing
        End Sub
        Friend Sub UpdateHistory(songorstream As String)
            TimerHistoryUpdate.Stop()
            If Settings.HistoryUpdateInterval = 0 Then
                TimerHistoryUpdate.Tag = songorstream
                UpdateHistory()
                Return
            Else
                TimerHistoryUpdate.Interval = Settings.HistoryUpdateInterval * 1000
                TimerHistoryUpdate.Tag = songorstream
                TimerHistoryUpdate.Start()
            End If
        End Sub
        Private Sub UpdateHistory()
            Dim songorstream As String = CStr(TimerHistoryUpdate.Tag)
            Dim existingindex As Integer = History.FindIndex(Function(p) p.Path.Equals(songorstream, StringComparison.OrdinalIgnoreCase))
            If existingindex >= 0 Then
                Dim existingsong As Song = History(existingindex)
                existingsong.PlayCount += CUShort(1)
                If existingsong.FirstPlayed = Nothing Then existingsong.FirstPlayed = DateTime.Now
                existingsong.LastPlayed = DateTime.Now
                History(existingindex) = existingsong
                'Debug.Print("Updated PlayCount for " + songorstream + " to " + existingsong.PlayCount.ToString)
                Skye.Common.Log.Write("History Updated " + songorstream + " (" + existingsong.PlayCount.ToString + If(existingsong.PlayCount = 1, " Play", " Plays") + ")")
                FrmPlayer.UpdateHistoryInPlaylist(songorstream)
            Else
                'Debug.Print("Song not found in history: " + songorstream)
            End If
            HistoryTotalPlayedSongs += CUInt(1)
            'Debug.Print("Total Play Count = " & HistoryTotalPlayedSongs.ToString & ", " & HistoryTotalPlayedSongsThisSession & " this Session")
            App.SongPlayData.IsValid = True
            HistoryChanged = True
        End Sub
        Friend Sub UpdateRandomHistory(songorstream As String)
            TimerRandomHistoryUpdate.Stop()
            If Settings.RandomHistoryUpdateInterval = 0 Then
                TimerRandomHistoryUpdate.Tag = songorstream
                UpdateRandomHistory()
                Return
            Else
                TimerRandomHistoryUpdate.Interval = Settings.RandomHistoryUpdateInterval * 1000
                TimerRandomHistoryUpdate.Tag = songorstream
                TimerRandomHistoryUpdate.Start()
            End If
        End Sub
        Private Sub UpdateRandomHistory()
            Dim songorstream As String = CStr(TimerRandomHistoryUpdate.Tag)
            FrmPlayer.AddToRandomHistory(songorstream)
        End Sub
        Friend Sub StopHistoryUpdates()
            TimerHistoryUpdate.Stop()
            TimerRandomHistoryUpdate.Stop()
            'Debug.Print("History Update Timers Stopped")
        End Sub
        Friend Sub SetHistoryAutoSaveTimer()
            TimerHistoryAutoSave.Stop()
            TimerHistoryAutoSave.Interval = Settings.HistoryAutoSaveInterval * 60 * 1000 'Convert minutes to milliseconds
            TimerHistoryAutoSave.Start()
            'Debug.Print("History AutoSave Timer Set to " & App.HistoryAutoSaveInterval.ToString & " minutes")
        End Sub
        Friend Function GetHistorySnapshot() As List(Of Song)
            SyncLock History
                Return History.ToList()
            End SyncLock
        End Function
        Friend Function IsFile(path As String) As Boolean
            If History.FindIndex(Function(p) p.Path = path And p.SourceType = MediaSourceTypes.File) >= 0 Then
                Return True
            Else
                Return False
            End If
        End Function
        Friend Function IsStream(path As String) As Boolean
            If History.FindIndex(Function(p) p.Path = path And p.SourceType = MediaSourceTypes.Stream) >= 0 Then
                Return True
            Else
                Return False
            End If
        End Function
        Friend Function IsAudioCD(path As String) As Boolean
            If History.FindIndex(Function(p) p.Path = path And p.SourceType = MediaSourceTypes.AudioCD) >= 0 Then
                Return True
            Else
                Return False
            End If
        End Function

        ' Play History Database (Play History) Methods
        Friend Sub InitializeHistoryDatabaseOnStartup()
            Using conn As New SQLiteConnection(HistoryDBConnectionString)
                conn.Open()
                Using cmd = conn.CreateCommand()
                    ' Writes WAL mode to the DB header once
                    cmd.CommandText = "PRAGMA journal_mode=WAL;"
                    cmd.ExecuteNonQuery()
                    ' Quick sanity check
                    cmd.CommandText = "PRAGMA quick_check;"
                    Dim result As String = Convert.ToString(cmd.ExecuteScalar())
                    If result <> "ok" Then
                        Skye.Common.Log.Write($"PLAY HISTORY DATABASE WARNING on Startup Quick Check: {result}")
                    End If
                End Using
            End Using
        End Sub
        Private Sub LoadPlayHistoryDatabase()
            If Not My.Computer.FileSystem.DirectoryExists(App.UserPath) Then
                My.Computer.FileSystem.CreateDirectory(App.UserPath)
            End If

            'Create the database file if it doesn't exist
            If Not File.Exists(HistoryDatabasePath) Then
                SQLiteConnection.CreateFile(HistoryDatabasePath)
            End If

            'Create the Plays table if needed
            Using connection As New SQLiteConnection(HistoryDBConnectionString)
                connection.Open()
                Dim createTableSql As String = "
                    CREATE TABLE IF NOT EXISTS Plays (
                        ID INTEGER PRIMARY KEY AUTOINCREMENT,
                        Path TEXT NOT NULL,
                        StartPlayTime DATETIME NOT NULL,
                        StopPlayTime DATETIME NOT NULL,
                        Duration INTEGER NOT NULL,
                        PlayTrigger TEXT NOT NULL
                    );"
                Using command As New SQLiteCommand(createTableSql, connection)
                    command.ExecuteNonQuery()
                End Using
            End Using

        End Sub
        Friend Sub LogPlayHistory(path As String, startTime As DateTime, stopTime As DateTime, durationSeconds As Integer, trigger As PlayTriggers)
            If durationSeconds < 0 Then Skye.Common.Log.Write("LogPlayHistory Duration was less than zero (" & durationSeconds.ToString & "), for " & path)
            If durationSeconds <= 0 Then durationSeconds = CInt((stopTime - startTime).TotalSeconds)
            Dim insertSql As String = "INSERT INTO Plays (Path, StartPlayTime, StopPlayTime, Duration, PlayTrigger) VALUES (@Path, @Start, @Stop, @Duration, @Trigger);"

            Using connection As New SQLiteConnection(HistoryDBConnectionString)
                connection.Open()
                Using command As New SQLiteCommand(insertSql, connection)
                    command.Parameters.AddWithValue("@Path", path)
                    command.Parameters.AddWithValue("@Start", startTime)
                    command.Parameters.AddWithValue("@Stop", stopTime)
                    command.Parameters.AddWithValue("@Duration", durationSeconds)
                    command.Parameters.AddWithValue("@Trigger", trigger.ToString)
                    command.ExecuteNonQuery()
                End Using
            End Using

        End Sub
        Friend Function GetPlayHistoryTable() As DataTable
            Dim dt As New DataTable()

            Try
                Using conn As New SQLiteConnection(HistoryDBConnectionString)
                    conn.Open()

                    Dim query As String = "SELECT * FROM Plays ORDER BY StartPlayTime DESC"
                    Using cmd As New SQLiteCommand(query, conn)
                        Using adapter As New SQLiteDataAdapter(cmd)
                            adapter.Fill(dt)
                        End Using
                    End Using

                End Using
            Catch ex As Exception
                Debug.Print("Error loading play history: " & ex.Message)
            End Try

            Return dt
        End Function
        Friend Function DeletePlayHistoryById(recordId As Integer) As Boolean
            Try
                Using conn As New SQLiteConnection(HistoryDBConnectionString)
                    conn.Open()

                    Dim query As String = "DELETE FROM Plays WHERE Id = @Id"
                    Using cmd As New SQLiteCommand(query, conn)
                        cmd.Parameters.AddWithValue("@Id", recordId)
                        Dim rowsAffected As Integer = cmd.ExecuteNonQuery()
                        Return rowsAffected > 0
                    End Using

                End Using

            Catch ex As Exception
                Debug.Print("Error deleting play record: " & ex.Message)
                Return False
            End Try
        End Function
        Friend Function GetSessionStats() As (Count As Integer, Duration As TimeSpan)
            Dim count As Integer = 0
            Dim duration As TimeSpan = TimeSpan.Zero

            Using conn As New SQLiteConnection(HistoryDBConnectionString)
                conn.Open()

                'Count plays this session
                Dim countQuery As String = "SELECT COUNT(*) FROM Plays WHERE StartPlayTime >= @SessionStart"
                Using cmd As New SQLiteCommand(countQuery, conn)
                    cmd.Parameters.AddWithValue("@SessionStart", HistoryThisSessionStartTime)
                    count = Convert.ToInt32(cmd.ExecuteScalar())
                End Using

                'Sum duration this session
                Dim durationQuery As String = "SELECT SUM(Duration) FROM Plays WHERE StartPlayTime >= @SessionStart"
                Using cmd As New SQLiteCommand(durationQuery, conn)
                    cmd.Parameters.AddWithValue("@SessionStart", HistoryThisSessionStartTime)
                    Dim totalSecondsObj = cmd.ExecuteScalar()
                    Dim totalSeconds As Double = If(IsDBNull(totalSecondsObj), 0, Convert.ToDouble(totalSecondsObj))
                    duration = TimeSpan.FromSeconds(totalSeconds)
                End Using
            End Using

            Return (count, duration)
        End Function
        Friend Function GetLifetimeStats() As (Count As Integer, Duration As TimeSpan)
            Dim count As Integer = 0
            Dim duration As TimeSpan = TimeSpan.Zero

            Using conn As New SQLiteConnection(HistoryDBConnectionString)
                conn.Open()

                ' Count all plays
                Dim countQuery As String = "SELECT COUNT(*) FROM Plays"
                Using cmd As New SQLiteCommand(countQuery, conn)
                    count = Convert.ToInt32(cmd.ExecuteScalar())
                End Using

                ' Sum all durations
                Dim durationQuery As String = "SELECT SUM(Duration) FROM Plays"
                Using cmd As New SQLiteCommand(durationQuery, conn)
                    Dim totalSecondsObj = cmd.ExecuteScalar()
                    Dim totalSeconds As Double = If(IsDBNull(totalSecondsObj), 0, Convert.ToDouble(totalSecondsObj))
                    duration = TimeSpan.FromSeconds(totalSeconds)
                End Using
            End Using

            Return (count, duration)
        End Function
        Friend Function GetPlays() As List(Of PlayRecord)
            Dim plays As New List(Of PlayRecord)

            Using conn As New SQLiteConnection(HistoryDBConnectionString)
                conn.Open()

                Dim sql = "SELECT ID, Path, StartPlayTime, StopPlayTime, Duration, PlayTrigger 
                   FROM Plays 
                   ORDER BY StartPlayTime ASC"

                Using cmd As New SQLiteCommand(sql, conn)
                    Using rdr As SQLiteDataReader = cmd.ExecuteReader()
                        While rdr.Read()
                            plays.Add(New PlayRecord With {
                                .ID = rdr.GetInt32(0),
                                .Path = rdr.GetString(1),
                                .StartPlayTime = DateTime.Parse(rdr.GetString(2)),
                                .StopPlayTime = DateTime.Parse(rdr.GetString(3)),
                                .Duration = rdr.GetInt32(4),
                                .PlayTrigger = rdr.GetString(5)
                            })
                        End While
                    End Using
                End Using
            End Using

            Return plays
        End Function
        Friend Sub Scrobble(play As PlayData, sourceType As MediaSourceTypes, playtimeMS As Long)
            If Not Settings.ScrobbleEnabled Then Exit Sub
            If play Is Nothing OrElse Not play.IsValid OrElse String.IsNullOrWhiteSpace(play.Path) Then Exit Sub
            If sourceType = MediaSourceTypes.Stream Then Exit Sub
            Dim startedAtUnix As Long = New DateTimeOffset(play.StartPlayTime.ToUniversalTime()).ToUnixTimeSeconds()
            Dim artist As String = Nothing
            Dim title As String = Nothing
            Dim album As String = Nothing
            Dim durationMS As Long = 0
            Select Case sourceType
                Case MediaSourceTypes.File
                    If Not IO.File.Exists(play.Path) Then Exit Sub
                    Try
                        Using tf = TagLib.File.Create(play.Path)
                            artist = tf.Tag.FirstPerformer
                            title = tf.Tag.Title
                            album = tf.Tag.Album
                            durationMS = CLng(tf.Properties.Duration.TotalMilliseconds)
                        End Using
                    Catch ex As Exception
                        Skye.Common.Log.Write($"Scrobble Tag Read Failed for {play.Path}: {ex.Message}")
                        Exit Sub
                    End Try
                Case MediaSourceTypes.AudioCD
                    ' Audio CD scrobbling not implemented yet
                    Exit Sub
            End Select
            If String.IsNullOrWhiteSpace(artist) OrElse String.IsNullOrWhiteSpace(title) Then Exit Sub

            If CanScrobbleListenBrainz() Then
                Dim token As String = Settings.ScrobbleListenBrainzToken
                Debug.Print($"Scrobbling To ListenBrainz: {artist} - {title} ({album}) at {startedAtUnix}")
                Task.Run(Async Function()
                             Await ScrobbleToListenBrainzAsync(token, artist, title, album, durationMS, startedAtUnix, playtimeMS)
                         End Function)
            End If
        End Sub
        Friend Sub SetListenBrainzNowPlaying(path As String, sourceType As MediaSourceTypes)
            If Not CanScrobbleListenBrainz() OrElse Not Settings.ScrobbleListenBrainzNowPlaying Then Exit Sub
            If String.IsNullOrWhiteSpace(path) Then Exit Sub
            If sourceType = MediaSourceTypes.Stream Then Exit Sub

            Dim artist As String = Nothing
            Dim title As String = Nothing
            Dim album As String = Nothing
            Dim durationMS As Long = 0

            Select Case sourceType
                Case MediaSourceTypes.File
                    If Not IO.File.Exists(path) Then Exit Sub
                    Try
                        Using tf = TagLib.File.Create(path)
                            artist = tf.Tag.FirstPerformer
                            title = tf.Tag.Title
                            album = tf.Tag.Album
                            durationMS = CLng(tf.Properties.Duration.TotalMilliseconds)
                        End Using
                    Catch ex As Exception
                        Skye.Common.Log.Write($"NowPlaying Tag Read Failed for {path}: {ex.Message}")
                        Exit Sub
                    End Try
                Case MediaSourceTypes.AudioCD
                    Exit Sub
            End Select

            If String.IsNullOrWhiteSpace(artist) OrElse String.IsNullOrWhiteSpace(title) Then Exit Sub

            Dim token As String = Settings.ScrobbleListenBrainzToken
            Dim myCts As Threading.CancellationTokenSource

            SyncLock _lbNowPlayingLock
                CancelPendingLBNowPlayingLocked()
                _lbNowPlayingCts = New Threading.CancellationTokenSource()
                myCts = _lbNowPlayingCts
            End SyncLock

            Dim ct As Threading.CancellationToken = myCts.Token

            Task.Run(Async Function()
                         Try
                             Await Task.Delay(TimeSpan.FromSeconds(4), ct)
                         Catch ex As OperationCanceledException
                             Exit Function
                         End Try

                         If ct.IsCancellationRequested Then Exit Function

                         Debug.Print($"Scrobbling Now Playing: {artist} - {title} ({album})")
                         Await ScrobbleNowPlayingToListenBrainzAsync(token, artist, title, album, durationMS)

                         SyncLock _lbNowPlayingLock
                             If _lbNowPlayingCts Is myCts Then
                                 _lbNowPlayingActive = True
                             End If
                         End SyncLock
                     End Function, ct)
        End Sub
        Friend Sub ClearListenBrainzNowPlaying()
            If Not CanScrobbleListenBrainz() OrElse Not Settings.ScrobbleListenBrainzNowPlaying Then Exit Sub

            Dim shouldClear As Boolean = False
            Dim token As String = Settings.ScrobbleListenBrainzToken

            SyncLock _lbNowPlayingLock
                CancelPendingLBNowPlayingLocked()
                shouldClear = _lbNowPlayingActive
                _lbNowPlayingActive = False
            End SyncLock

            If Not shouldClear Then Exit Sub

            Debug.Print("Scrobbling - Clearing Now Playing on ListenBrainz")
            Task.Run(Async Function()
                         Await ScrobbleClearNowPlayingOnListenBrainzAsync(token)
                     End Function)
        End Sub
        Private Sub CancelPendingLBNowPlayingLocked()
            If _lbNowPlayingCts IsNot Nothing Then
                Try
                    _lbNowPlayingCts.Cancel()
                Catch ex As ObjectDisposedException
                End Try
                _lbNowPlayingCts.Dispose()
                _lbNowPlayingCts = Nothing
            End If
        End Sub
        Private Async Function ScrobbleToListenBrainzAsync(token As String, artist As String, title As String, album As String, durationMS As Long, startedAtUnix As Long, playedtimeMS As Long) As Task
            If String.IsNullOrWhiteSpace(token) Then Exit Function
            Dim trackMetadata As New Dictionary(Of String, Object) From {
                {"artist_name", artist.Trim()},
                {"track_name", title.Trim()}
            }
            If Not String.IsNullOrWhiteSpace(album) Then
                trackMetadata("release_name") = album.Trim()
            End If
            Dim additionalInfo As New Dictionary(Of String, Object) From {
                {"submission_client", "SkyeMusic"},
                {"submission_client_version", "2.0"}
            }
            If durationMS > 0 Then
                additionalInfo("duration_ms") = durationMS
            End If
            If playedtimeMS > 0 Then
                additionalInfo("duration_played_ms") = playedtimeMS
            End If
            trackMetadata("additional_info") = additionalInfo
            Dim bodyObj As New Dictionary(Of String, Object) From {
                {"listen_type", "single"},
                {"payload", New Object() {
                    New Dictionary(Of String, Object) From {
                        {"listened_at", startedAtUnix},
                        {"track_metadata", trackMetadata}
                    }
                }}
            }
            Dim json As String = JsonSerializer.Serialize(bodyObj)

            Try
                Using req As New HttpRequestMessage(HttpMethod.Post, "https://api.listenbrainz.org/1/submit-listens")
                    req.Headers.TryAddWithoutValidation("Authorization", $"Token {token.Trim()}")
                    req.Headers.UserAgent.ParseAdd("SkyeMusic/2.0 (https://github.com/YodeSkye/SkyeMusic)")
                    req.Content = New StringContent(json, Encoding.UTF8, "application/json")
                    Using resp As HttpResponseMessage = Await ScrobbleHttpClient.SendAsync(req).ConfigureAwait(False)
                        If Not resp.IsSuccessStatusCode Then
                            Dim errBody As String = Await resp.Content.ReadAsStringAsync().ConfigureAwait(False)
                            Skye.Common.Log.Write($"ListenBrainz scrobble failed ({CInt(resp.StatusCode)}): {errBody}")
                        End If
                    End Using
                End Using
            Catch ex As Exception
                Skye.Common.Log.Write($"ListenBrainz scrobble error: {ex.Message}")
            End Try
        End Function
        Private Async Function ScrobbleNowPlayingToListenBrainzAsync(token As String, artist As String, title As String, album As String, durationMS As Long) As Task
            If String.IsNullOrWhiteSpace(token) Then Exit Function
            'Debug.Print($"[LB] Token len={token.Length} val='{token}'")
            Dim trackMetadata As New Dictionary(Of String, Object) From {
                {"artist_name", artist.Trim()},
                {"track_name", title.Trim()}
            }
            If Not String.IsNullOrWhiteSpace(album) Then
                trackMetadata("release_name") = album.Trim()
            End If
            Dim additionalInfo As New Dictionary(Of String, Object) From {
                {"submission_client", "SkyeMusic"},
                {"submission_client_version", "2.0"}
            }
            If durationMS > 0 Then
                additionalInfo("duration_ms") = durationMS
            End If
            trackMetadata("additional_info") = additionalInfo
            Dim bodyObj As New Dictionary(Of String, Object) From {
                {"listen_type", "playing_now"},
                {"payload", New Object() {
                    New Dictionary(Of String, Object) From {
                        {"track_metadata", trackMetadata}
                    }
                }}
            }
            Dim json As String = JsonSerializer.Serialize(bodyObj)

            Try
                Using req As New HttpRequestMessage(HttpMethod.Post, "https://api.listenbrainz.org/1/submit-listens")
                    req.Headers.TryAddWithoutValidation("Authorization", $"Token {token.Trim()}")
                    req.Headers.UserAgent.ParseAdd("SkyeMusic/2.0 (https://github.com/YodeSkye/SkyeMusic)")
                    req.Content = New StringContent(json, Encoding.UTF8, "application/json")
                    Using resp As HttpResponseMessage = Await ScrobbleHttpClient.SendAsync(req).ConfigureAwait(False)
                        ''Debug.Print($"[LB] {CInt(resp.StatusCode)} -> {resp}")
                        If Not resp.IsSuccessStatusCode Then
                            Dim errBody As String = Await resp.Content.ReadAsStringAsync().ConfigureAwait(False)
                            Skye.Common.Log.Write($"ListenBrainz playing_now failed ({CInt(resp.StatusCode)}): {errBody}")
                        End If
                    End Using
                End Using
            Catch ex As Exception
                Skye.Common.Log.Write($"ListenBrainz playing_now error: {ex.Message}")
            End Try
        End Function
        Private Async Function ScrobbleClearNowPlayingOnListenBrainzAsync(token As String) As Task
            If String.IsNullOrWhiteSpace(token) Then Exit Function
            Dim bodyObj As New Dictionary(Of String, Object) From {
                {"client", "SkyeMusic"}
            }
            Dim json As String = JsonSerializer.Serialize(bodyObj)

            Try
                Using req As New HttpRequestMessage(HttpMethod.Post, "https://api.listenbrainz.org/1/playing-now/delete")
                    req.Headers.TryAddWithoutValidation("Authorization", $"Token {token.Trim()}")
                    req.Headers.UserAgent.ParseAdd("SkyeMusic/2.0 (https://github.com/YodeSkye/SkyeMusic)")
                    req.Content = New StringContent(json, Encoding.UTF8, "application/json")
                    Using resp As HttpResponseMessage = Await ScrobbleHttpClient.SendAsync(req).ConfigureAwait(False)
                        'Debug.Print($"[LB] {CInt(resp.StatusCode)} -> {resp}")
                        ' 200 OK = cleared (or nothing active), 404 = active track is from a different client
                        If Not resp.IsSuccessStatusCode AndAlso resp.StatusCode <> Net.HttpStatusCode.NotFound Then
                            Dim errBody As String = Await resp.Content.ReadAsStringAsync().ConfigureAwait(False)
                            Skye.Common.Log.Write($"ListenBrainz clear playing_now failed ({CInt(resp.StatusCode)}): {errBody}")
                        End If
                    End Using
                End Using
            Catch ex As Exception
                Skye.Common.Log.Write($"ListenBrainz clear playing_now error: {ex.Message}")
            End Try
        End Function

        ' Volume
        Private Async Sub StartSystemVolumeMonitor()
            ' Cancel any previous monitor if it exists
            If _volCts IsNot Nothing Then
                Try : _volCts.Cancel() : Catch : End Try
            End If

            _volCts = New CancellationTokenSource()
            _volTimer = New PeriodicTimer(TimeSpan.FromMilliseconds(100))

            ' Reset last-known values so first tick always fires events
            _lastVol = -1
            _lastMute = Not _audioEndpoint.AudioEndpointVolume.Mute

            Dim ct = _volCts.Token

            Try
                While Await _volTimer.WaitForNextTickAsync(ct)

                    ' Read system volume + mute
                    Dim vol As Integer = CInt(_audioEndpoint.AudioEndpointVolume.MasterVolumeLevelScalar * 100)
                    Dim mute As Boolean = _audioEndpoint.AudioEndpointVolume.Mute

                    ' Detect volume change
                    If vol <> _lastVol Then
                        _lastVol = vol
                        RaiseEvent SystemVolumeChanged(vol)
                    End If

                    ' Detect mute change
                    If mute <> _lastMute Then
                        _lastMute = mute
                        RaiseEvent SystemMuteChanged(mute)
                    End If

                End While

            Catch ex As OperationCanceledException
                ' Normal shutdown — ignore
            Catch ex As Exception
                ' Optional: log or handle unexpected errors
            End Try
        End Sub
        Friend Function GetSystemVolume() As Integer
            If _audioEndpoint Is Nothing Then Return 0
            Try
                ' Read scalar (0.0 to 1.0) and convert to whole integer percentage (0 to 100)
                Dim scalar As Single = _audioEndpoint.AudioEndpointVolume.MasterVolumeLevelScalar
                Return CInt(Math.Round(scalar * 100.0F))
            Catch
                Return 0
            End Try
        End Function
        Friend Sub SetSystemVolume(newVolumePercent As Integer)
            If _audioEndpoint Is Nothing Then Exit Sub

            ' Clamp 0–100
            Dim newVolumeBoost As Integer = Math.Max(100, Math.Min(150, newVolumePercent))
            'Dim newVolumeBoost As Integer
            'If Settings.AudioOutputModule = AudioOutputModuleTypes.DirectSound Then
            '    newVolumeBoost = Math.Max(100, Math.Min(150, newVolumePercent))
            'Else
            '    newVolumeBoost = Math.Min(100, newVolumePercent) ' WRONG
            'End If
            If newVolumePercent < 0 Then newVolumePercent = 0
            If newVolumePercent > 100 Then newVolumePercent = 100

            ' Convert to scalar (0.0–1.0)
            Dim scalar As Single = CSng(newVolumePercent / 100.0F)

            Try
                FrmPlayer.SetPlayerVolume(newVolumeBoost) ' Update the player volume (boosted)
                _audioEndpoint.AudioEndpointVolume.MasterVolumeLevelScalar = scalar ' Update the system volume (0.0–1.0)
            Catch
            End Try

        End Sub
        Friend Sub AdjustSystemVolume(delta As Integer)
            If VoiceAudioIsDucked Then
                ' If currently ducked, update the baseline volume so it restores to the new level
                If Settings.AudioOutputModule = AudioOutputModuleTypes.DirectSound Then
                    VoiceOriginalVolume = Math.Clamp(VoiceOriginalVolume + delta, 0, 150)
                Else
                    VoiceOriginalVolume = Math.Clamp(VoiceOriginalVolume + delta, 0, 100)
                End If
            Else
                ' If idle, change the live volume and UI state directly
                Dim currentVol As Integer = FrmPlayer.BtnVolume.VolumePercent
                Dim newVol As Integer
                If Settings.AudioOutputModule = AudioOutputModuleTypes.DirectSound Then
                    newVol = Math.Clamp(currentVol + delta, 0, 150)
                Else
                    newVol = Math.Clamp(currentVol + delta, 0, 100)
                End If
                ' Apply to your audio endpoint / UI controller
                SetSystemVolume(newVol)
                If FrmPlayer IsNot Nothing AndAlso Not FrmPlayer.IsDisposed Then
                    FrmPlayer.BtnVolume.VolumePercent = newVol
                    FrmPlayer.BtnVolume.Invalidate()
                End If
            End If
        End Sub
        Friend Sub SetSystemMute(isMuted As Boolean)
            If _audioEndpoint Is Nothing Then Exit Sub

            Try
                _audioEndpoint.AudioEndpointVolume.Mute = isMuted
            Catch
                ' Optional: log or ignore
            End Try
        End Sub

        ' Companion Server
        Friend Sub SetCompanionServer(Optional forcestop As Boolean = False)
            If Settings.EnableCompanionServer AndAlso Not CompanionServerRunning Then
                ' Start Companion Server
                If CompanionControlServer.Start(Settings.CompanionServerPort) Then
                    Debug.Print("<< COMPANION SERVER STARTED >>")
                    Skye.Common.Log.Write("Companion Server Started on Port " & Settings.CompanionServerPort)
                    CompanionServerRunning = True
                Else
                    Debug.Print("<< COMPANION SERVER FAILED TO START >>")
                    CompanionServerRunning = False
                End If
            ElseIf Not Settings.EnableCompanionServer OrElse forcestop Then
                ' Stop Companion Server
                If CompanionServerRunning Then
                    CompanionControlServer.Stop()
                    Debug.Print("<< COMPANION SERVER STOPPED >>")
                    Skye.Common.Log.Write("Companion Server Stopped")
                    CompanionServerRunning = False
                End If
            End If
            FrmOptions?.UpdateCompanionServerTooltip()
        End Sub
        Friend Sub BroadcastNowPlaying()
            Try
                If Not CompanionServerRunning Then Exit Sub

                ' Build the message on the UI thread (fast)
                Dim msg As String = Nothing
                FrmPlayer.Invoke(Sub()
                                     msg = FrmPlayer.BuildNowPlayingMessage()
                                 End Sub)

                ' Do the blocking network send on a background thread
                Task.Run(Sub()
                             Try
                                 CompanionControlServer.Broadcast(msg)
                             Catch ex As Exception
                                 Skye.Common.Log.Write("BroadcastNowPlaying Task Error: " & ex.Message)
                             End Try
                         End Sub)

            Catch ex As Exception
                Skye.Common.Log.Write("BroadcastNowPlaying Error: " & ex.Message)
            End Try
        End Sub
        Public Function GetServerIPv4() As String
            Dim host = Dns.GetHostName()
            Dim entry = Dns.GetHostEntry(host)

            For Each ip In entry.AddressList
                If ip.AddressFamily = AddressFamily.InterNetwork Then
                    Return ip.ToString()
                End If
            Next

            Return "0.0.0.0" ' fallback if no IPv4 found
        End Function

        ' Audio Streaming
        Friend Sub StartAudioStreaming()
            If Settings.EnableAudioStreaming Then LiveAudioServer.Start(Settings.AudioStreamingPort)
        End Sub
        Friend Sub StopAudioStreaming()
            LiveAudioServer.Stop()
        End Sub

        ' Speech Recognition
        Friend Sub InitializeVoiceEngine()
            If Settings.EnableVoiceCommands AndAlso VoiceEngine Is Nothing Then
                VoiceEngine = New VoiceController()
                Skye.Common.Log.Write("Voice Engine Initialized")
            End If
        End Sub
        Friend Sub ShutdownVoiceEngine()
            If VoiceEngine IsNot Nothing Then
                VoiceEngine.Dispose()
                VoiceEngine = Nothing
                Skye.Common.Log.Write("Voice Engine Shutdown")
            End If
        End Sub
        Private Sub OnVoicePushToTalkActiveChanged(ByVal isActive As Boolean)
            If CurrentMute Then Exit Sub
            If isActive Then
                ' --- PTT OPENED ---
                ' 1. Start or restart the 5-second safety timer
                VoicePushToTalkTimer.Stop()
                VoicePushToTalkTimer.Start()

                ' 2. Lower/duck playback audio
                VoiceDuckAudioVolume()

                ' 3. Optional: Play activation chime / show UI overlay
                'Debug.WriteLine("[PTT STATE] Activated — Audio ducked & timer started.")
            Else
                ' --- PTT CLOSED ---
                ' 1. Stop safety timer
                VoicePushToTalkTimer.Stop()

                ' 2. Restore playback audio to normal
                VoiceRestoreAudioVolume()

                ' 3. Optional: Play deactivation chime / hide UI overlay
                'Debug.WriteLine("[PTT STATE] Deactivated — Audio restored & timer stopped.")
            End If
        End Sub
        Private Sub VoiceDuckAudioVolume()
            If _audioEndpoint Is Nothing Then Exit Sub

            ' 1. Grab the FULL volume including boost (0-150) straight from the player UI!
            Dim currentUIVol As Integer = If(FrmPlayer IsNot Nothing, FrmPlayer.BtnVolume.VolumePercent, GetSystemVolume())

            ' Guard: Don't duck if volume is already at or below target
            If currentUIVol <= VOICEPTT_DUCK_VOLUME_TARGET Then
                VoiceAudioIsDucked = False
                Return
            End If

            VoiceOriginalVolume = currentUIVol
            VoiceAudioIsDucked = True

            ' 3. Drop Windows Master Volume scalar to 20%
            _audioEndpoint.AudioEndpointVolume.MasterVolumeLevelScalar = CSng(VOICEPTT_DUCK_VOLUME_TARGET / 100.0F)
            'Debug.WriteLine($"[PTT DUCK] Ducked master volume. Saved boosted state: {VoiceOriginalVolume}%")

        End Sub
        Private Sub VoiceRestoreAudioVolume()
            If _audioEndpoint Is Nothing Then Exit Sub

            If VoiceAudioIsDucked AndAlso VoiceOriginalVolume >= 0 Then
                SetSystemVolume(VoiceOriginalVolume)
                If FrmPlayer IsNot Nothing AndAlso Not FrmPlayer.IsDisposed Then
                    'Debug.Print("Restoring BtnVolume to original boosted value: " & VoiceOriginalVolume.ToString())
                    FrmPlayer.BtnVolume.VolumePercent = VoiceOriginalVolume
                    FrmPlayer.BtnVolume.Invalidate()
                    ' Debug.WriteLine($"BtnVolume current _volumePercent is: {FrmPlayer.BtnVolume.VolumePercent}")
                End If
                'Debug.WriteLine($"[PTT RESTORE] Restored Master System & VLC Player to {VoiceOriginalVolume}%")
            End If

            ' Reset state
            VoiceOriginalVolume = -1
            VoiceAudioIsDucked = False
        End Sub

    End Module

    <ToolboxItem(True)>
    <DefaultEvent("Click")>
    Friend Class VolumeButton
        Inherits Button

        ' Declarations
        Private Const BAR_WIDTH As Integer = 9
        Private Const ICON_SIZE As Integer = 16
        Private Const ICON_PADDING As Integer = 6
        Private _volumePercent As Integer = 0
        Private _isMuted As Boolean = False
        Private _iconImage As Image = Nothing
        Private _barBackColor As Color = Color.FromArgb(60, 60, 60)
        Private _barFillColor As Color = Color.FromArgb(0, 120, 215)
        Private _muteXColor As Color = Color.Red
        Private _textColor As Color = Color.White
        Private ReadOnly _maxStickCount As Integer = 4 ' how many ticks to stick at 100
        Private _maxStickCurrent As Integer = 0

        ' Designer Properties
        <Category("Volume"), Description("Current volume percent (0-100, 150 with boost)."), DefaultValue(0)>
        Public Property VolumePercent As Integer
            Get
                Return _volumePercent
            End Get
            Set(value As Integer)
                Dim v = Math.Max(0, Math.Min(150, value))
                If _volumePercent <> v Then
                    _volumePercent = v
                    ' TEMPORARY DEBUG: Trace who is setting volume to 100
                    'If v = 100 Then
                    '    Debug.WriteLine("[VOLUME SET TO 100 STACK TRACE]:" & Environment.NewLine & Environment.StackTrace)
                    'End If
                    Me.Invalidate()
                End If
            End Set
        End Property
        <Category("Volume"),
     Description("Whether the system is muted."),
     DefaultValue(False)>
        Public Property IsMuted As Boolean
            Get
                Return _isMuted
            End Get
            Set(value As Boolean)
                If _isMuted <> value Then
                    _isMuted = value
                    Me.Invalidate()
                End If
            End Set
        End Property
        <Category("Appearance"),
     Description("16x16 icon drawn in the upper-left."),
     Browsable(True),
     DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)>
        Public Property IconImage As Image
            Get
                Return _iconImage
            End Get
            Set(value As Image)
                _iconImage = value
                Me.Invalidate()
            End Set
        End Property
        <Category("Appearance"),
     Description("Background color of the volume bar."),
     Browsable(True),
     DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)>
        Public Property BarBackColor As Color
            Get
                Return _barBackColor
            End Get
            Set(value As Color)
                _barBackColor = value
                Me.Invalidate()
            End Set
        End Property
        <Category("Appearance"),
     Description("Fill color of the volume bar."),
     Browsable(True),
     DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)>
        Public Property BarFillColor As Color
            Get
                Return _barFillColor
            End Get
            Set(value As Color)
                _barFillColor = value
                Me.Invalidate()
            End Set
        End Property
        <Category("Appearance"),
     Description("Color of the mute X overlay."),
     Browsable(True),
     DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)>
        Public Property MuteXColor As Color
            Get
                Return _muteXColor
            End Get
            Set(value As Color)
                _muteXColor = value
                Me.Invalidate()
            End Set
        End Property
        <Category("Appearance"),
     Description("Color of the percent text."),
     Browsable(True),
     DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)>
        Public Property TextColor As Color
            Get
                Return _textColor
            End Get
            Set(value As Color)
                _textColor = value
                Me.Invalidate()
            End Set
        End Property

        ' Control Events
        Public Sub New()
            Me.DoubleBuffered = True
            Me.FlatStyle = FlatStyle.Standard
        End Sub
        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            MyBase.OnMouseWheel(e)
            If DesignMode Then Exit Sub
            Dim newVol As Integer = VolumePercent

            If e.Delta > 0 Then
                ' Scrolling UP
                If newVol < 100 Then
                    ' Normal increase below 100
                    newVol = Math.Min(100, newVol + 2)
                    _maxStickCurrent = 0
                ElseIf newVol = 100 Then
                    If App.IsVolumeBoostEnabled Then
                        ' We are at 100 → stick here for a few ticks
                        _maxStickCurrent += 1
                        If _maxStickCurrent < _maxStickCount Then
                            ' Stay at 100
                            newVol = 100
                        Else
                            ' Stick time over → allow boost
                            newVol = 102
                        End If
                    End If
                Else
                    ' Already above 100 → normal boost increments
                    newVol = Math.Min(150, newVol + 2)
                End If
            Else
                ' Scrolling DOWN
                newVol = Math.Max(0, newVol - 2)
                _maxStickCurrent = 0
            End If

            VolumePercent = newVol
            App.SetSystemVolume(newVol)
        End Sub
        Protected Overrides Sub OnClick(e As EventArgs)
            MyBase.OnClick(e)

            If DesignMode Then Exit Sub

            IsMuted = Not IsMuted
            App.SetSystemMute(IsMuted)
        End Sub
        Protected Overrides Sub OnPaint(pe As PaintEventArgs)
            MyBase.OnPaint(pe)

            Dim g = pe.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.ClearTypeGridFit
            Dim rect = Me.ClientRectangle

            ' Draw Icon
            If _iconImage IsNot Nothing Then
                g.DrawImage(_iconImage, ICON_PADDING, ICON_PADDING, ICON_SIZE, ICON_SIZE)
            End If

            ' Bar Rectangle
            Dim barRight = rect.Right - 6
            Dim barLeft = barRight - BAR_WIDTH
            Dim barTop = ICON_PADDING
            Dim barBottom = rect.Bottom - ICON_PADDING
            Dim barRect As New Rectangle(barLeft, barTop, BAR_WIDTH, barBottom - barTop)

            ' Bar Background
            Using backBrush As New SolidBrush(_barBackColor)
                Dim path = RoundedRect(barRect, 4)
                g.FillPath(backBrush, path)
            End Using

            ' Bar Fill
            If Not _isMuted AndAlso _volumePercent > 0 Then
                Dim visualPercent As Integer = Math.Min(_volumePercent, 100)
                Dim fillHeight As Integer = CInt((visualPercent / 100.0F) * barRect.Height)
                Dim w As Integer = BAR_WIDTH - 2
                Dim h As Integer = fillHeight
                Dim x As Integer = barRect.Left + 1
                Dim y As Integer = barRect.Bottom - h

                Using fillBrush As New SolidBrush(_barFillColor)
                    Dim oldClip = g.Clip
                    g.SetClip(barRect)
                    If h < w Then
                        ' --- CIRCLE MODE ---
                        Dim d As Integer = Math.Min(h, w)
                        ' Force odd diameter to prevent wiggle
                        If d Mod 2 = 0 Then d -= 1
                        Dim cx As Integer = x + (w - d) \ 2
                        Dim cy As Integer = barRect.Bottom - d
                        g.FillEllipse(fillBrush, cx, cy, d, d)
                    Else
                        ' --- CAPSULE MODE ---
                        Dim fillRect As New Rectangle(x, y, w, h)
                        Dim path As GraphicsPath = Capsule(fillRect)
                        g.FillPath(fillBrush, path)
                    End If
                    g.Clip = oldClip
                End Using
            End If

            ' Percent Text
            'Debug.Print("VolumeButton OnPaint: _volumePercent = " & _volumePercent.ToString() & ", _isMuted = " & _isMuted.ToString())
            Dim percentText As String
            Dim percentFont As Font
            If _isMuted Then
                percentText = "0%"
                percentFont = New Font(Me.Font.FontFamily, Me.Font.Size - 2.0F, Me.Font.Style)
            ElseIf _volumePercent = 100 Then
                percentText = "MAX"
                percentFont = New Font(Me.Font.FontFamily, Me.Font.Size - 3.5F, FontStyle.Bold)
            ElseIf _volumePercent < 100 Then
                percentText = _volumePercent.ToString() & "%"
                percentFont = New Font(Me.Font.FontFamily, Me.Font.Size - 2.0F, Me.Font.Style)
            Else
                percentText = "+" & (_volumePercent - 100).ToString
                percentFont = New Font(Me.Font.FontFamily, Me.Font.Size - 2.0F, FontStyle.Bold)
            End If
            Using percentFont
                Using textBrush As New SolidBrush(_textColor)
                    Dim textSize = g.MeasureString(percentText, percentFont)
                    Dim textX As Single = barLeft - textSize.Width
                    Dim textY As Single = (rect.Height - textSize.Height) / 1.3F
                    g.DrawString(percentText, percentFont, textBrush, textX, textY)
                End Using
            End Using

            ' --- Draw Mute X ---
            If _isMuted Then
                Using p As New Pen(_muteXColor, 6)
                    p.StartCap = LineCap.Round
                    p.EndCap = LineCap.Round

                    g.DrawLine(p, rect.Left + 8, rect.Top + 8, rect.Right - 8, rect.Bottom - 8)
                    g.DrawLine(p, rect.Left + 8, rect.Bottom - 8, rect.Right - 8, rect.Top + 8)
                End Using
            End If

        End Sub

        ' Methods
        Private Function RoundedRect(r As Rectangle, radius As Integer) As GraphicsPath
            Dim path As New GraphicsPath()
            Dim d = radius * 2

            path.AddArc(r.X, r.Y, d, d, 180, 90)
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90)
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
            path.CloseFigure()

            Return path
        End Function
        Private Function Capsule(rect As Rectangle) As GraphicsPath
            Dim path As New GraphicsPath()

            If rect.Height > rect.Width Then
                ' Vertical capsule
                Dim r As Integer = rect.Width
                path.AddArc(rect.X, rect.Y, r, r, 180, 180)
                path.AddArc(rect.X, rect.Bottom - r, r, r, 0, 180)
            ElseIf rect.Width > rect.Height Then
                ' Horizontal capsule
                Dim r As Integer = rect.Height
                path.AddArc(rect.X, rect.Y, r, r, 90, 180)
                path.AddArc(rect.Right - r, rect.Y, r, r, 270, 180)
            Else
                ' Perfect circle
                path.AddEllipse(rect)
            End If
            path.CloseFigure()

            Return path
        End Function

    End Class
    Friend Class SmoothPictureBox
        Inherits PictureBox

        Private _oldImage As Bitmap
        Private _newImage As Bitmap
        Private _alpha As Single = 1.0F
        Private WithEvents FadeTimer As New System.Windows.Forms.Timer()
        Private _badgeCount As Integer = 0

        <Browsable(False)>
        <DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
        Public Property BadgeCount As Integer
            Get
                Return _badgeCount
            End Get
            Set(value As Integer)
                _badgeCount = value
                Me.Invalidate()
            End Set
        End Property

        Public Sub New()
            Me.SetStyle(ControlStyles.AllPaintingInWmPaint Or
                        ControlStyles.UserPaint Or
                        ControlStyles.OptimizedDoubleBuffer, True)
            Me.SizeMode = PictureBoxSizeMode.Zoom
            FadeTimer.Interval = 16 ' ~60 FPS
        End Sub
        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                FadeTimer?.Stop()
                FadeTimer?.Dispose()
                _oldImage?.Dispose()
                _newImage?.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
        Protected Overrides Sub OnPaint(pe As PaintEventArgs)
            Dim g As Graphics = pe.Graphics
            g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
            g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic

            ' Clear background completely
            Using bgBrush As New SolidBrush(Me.BackColor)
                g.FillRectangle(bgBrush, Me.ClientRectangle)
            End Using

            Try
                ' If actively crossfading, draw both old (fading out) and new (fading in)
                If FadeTimer.Enabled AndAlso _oldImage IsNot Nothing Then
                    DrawImageZoom(g, _oldImage, 1.0F - _alpha)
                    DrawImageZoom(g, _newImage, _alpha)
                Else
                    ' When static, draw current image using identical zoom math
                    If Me.Image IsNot Nothing Then
                        DrawImageZoom(g, Me.Image, 1.0F)
                    End If
                End If
            Catch
                ' Safe fallback if GDI+ locks during paint
                MyBase.OnPaint(pe)
            End Try

            ' Draw badge overlay if count is greater than 1
            If _badgeCount > 1 Then
                Dim badgeSize As Integer = 28
                Dim badgeRect As New Rectangle(Me.Width - badgeSize - 6, 6, badgeSize, badgeSize)

                Using bgBrush As New SolidBrush(App.CurrentTheme.BackColor)
                    g.FillEllipse(bgBrush, badgeRect)
                End Using

                Dim overlayText As String = _badgeCount.ToString()
                Using f As New Font("Segoe UI", 12, FontStyle.Bold),
                      textBrush As New SolidBrush(App.CurrentTheme.TextColor),
                      sf As New StringFormat With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Center}

                    badgeRect.Offset(1, 1)
                    g.DrawString(overlayText, f, textBrush, badgeRect, sf)
                End Using
            End If

        End Sub

        Private Sub FadeTimer_Tick(sender As Object, e As EventArgs) Handles FadeTimer.Tick
            _alpha += 0.02F ' Adjust this value for faster/slower fade speed

            If _alpha >= 1.0F Then
                _alpha = 1.0F
                FadeTimer.Stop()

                _oldImage?.Dispose()
                _oldImage = Nothing
            End If

            Me.Invalidate()
        End Sub

        ''' <summary>
        ''' Crossfades to a new image safely without GDI+ memory conflicts.
        ''' </summary>
        Public Sub SetImageWithFade(newImg As Image)
            FadeTimer.Stop()

            ' Clean up previous snapshot
            _oldImage?.Dispose()
            _oldImage = Nothing

            ' Snapshot current visible art as old image
            If Me.Image IsNot Nothing Then
                Try
                    _oldImage = New Bitmap(Me.Image)
                Catch
                    _oldImage = Nothing
                End Try
            End If

            ' Detach and clone new image safely
            If newImg IsNot Nothing Then
                Try
                    _newImage = New Bitmap(newImg)
                Catch
                    _newImage = Nothing
                End Try
            Else
                _newImage = Nothing
            End If

            ' Assign base image reference
            Dim prevBase As Image = Me.Image
            Me.Image = _newImage
            prevBase?.Dispose()

            ' If no old image exists, skip animation
            If _oldImage Is Nothing OrElse _newImage Is Nothing Then
                Me.Invalidate()
                Exit Sub
            End If

            _alpha = 0.0F
            FadeTimer.Start()
        End Sub
        Private Sub DrawImageZoom(g As Graphics, img As Image, alpha As Single)
            If img Is Nothing OrElse alpha <= 0.0F Then Exit Sub

            Dim cm As New ColorMatrix With {.Matrix33 = alpha}
            Using ia As New ImageAttributes()
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap)

                Dim srcW As Single = img.Width
                Dim srcH As Single = img.Height
                Dim destW As Single = Me.ClientSize.Width
                Dim destH As Single = Me.ClientSize.Height

                If srcW = 0 OrElse srcH = 0 OrElse destW = 0 OrElse destH = 0 Then Exit Sub

                Dim scale As Single = Math.Min(destW / srcW, destH / srcH)
                Dim drawW As Integer = CInt(Math.Round(srcW * scale))
                Dim drawH As Integer = CInt(Math.Round(srcH * scale))
                Dim drawX As Integer = CInt((destW - drawW) / 2.0F)
                Dim drawY As Integer = CInt((destH - drawH) / 2.0F)

                Dim destRect As New Rectangle(drawX, drawY, drawW, drawH)
                g.DrawImage(img, destRect, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia)
            End Using
        End Sub

    End Class
    Friend Class FormDragFilter
        Implements IMessageFilter

        Private ReadOnly _targetForm As Form

        Friend Sub New(targetForm As Form)
            _targetForm = targetForm
        End Sub

        Friend Function PreFilterMessage(ByRef m As Message) As Boolean Implements IMessageFilter.PreFilterMessage
            If m.Msg = Skye.WinAPI.WM_LBUTTONDOWN_CLIENT AndAlso _targetForm.WindowState = FormWindowState.Normal Then
                Dim c As Control = Control.FromHandle(m.HWnd)
                If c IsNot Nothing AndAlso (TypeOf c Is Form OrElse
                                            TypeOf c Is TabPage OrElse
                                            TypeOf c Is Panel OrElse
                                            TypeOf c Is GroupBox OrElse
                                            TypeOf c Is Label OrElse
                                            TypeOf c Is UserControl) Then
                    Skye.WinAPI.ReleaseCapture()
                    Skye.WinAPI.SendMessage(_targetForm.Handle, Skye.WinAPI.WM_NCLBUTTONDOWN, Skye.WinAPI.HT_CAPTION, 0)
                    Return True ' Intercept message so Windows takes over dragging natively
                End If
            End If
            Return False
        End Function

    End Class

End Namespace