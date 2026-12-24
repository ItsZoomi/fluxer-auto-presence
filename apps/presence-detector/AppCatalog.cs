namespace FluxerPresenceDetector;

/// <summary>
/// Static knowledge about well known executables: coding tools, games that are not installed
/// through Steam, and applications that must never be mistaken for a game.
/// </summary>
internal static class AppCatalog
{
    /// <summary>Executable name (lower case) -> friendly app name. Reported as "coding" activity.</summary>
    public static readonly Dictionary<string, string> CodingApps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["code.exe"] = "Visual Studio Code",
        ["code - insiders.exe"] = "Visual Studio Code Insiders",
        ["codeosscode.exe"] = "VSCodium",
        ["vscodium.exe"] = "VSCodium",
        ["devenv.exe"] = "Visual Studio",
        ["studio64.exe"] = "Android Studio",
        ["studio.exe"] = "Android Studio",
        ["dnspy.exe"] = "dnSpy",
        ["dnspy-x86.exe"] = "dnSpy",
        ["dnspy-x64.exe"] = "dnSpy",
        ["dnspy.64.exe"] = "dnSpy",
        ["dnspyconsole.exe"] = "dnSpy",
        ["ilspycmd.exe"] = "ILSpy",
        ["idea64.exe"] = "IntelliJ IDEA",
        ["idea.exe"] = "IntelliJ IDEA",
        ["rider64.exe"] = "JetBrains Rider",
        ["pycharm64.exe"] = "PyCharm",
        ["pycharm.exe"] = "PyCharm",
        ["webstorm64.exe"] = "WebStorm",
        ["goland64.exe"] = "GoLand",
        ["clion64.exe"] = "CLion",
        ["zed.exe"] = "Zed",
        ["unity.exe"] = "Unity Editor",
        ["unityhub.exe"] = "Unity Hub",
        ["eclipse.exe"] = "Eclipse",
        ["sublime_text.exe"] = "Sublime Text",
        ["notepad++.exe"] = "Notepad++",
        ["nvim.exe"] = "Neovim",
        ["neovim.exe"] = "Neovim",
        ["x64dbg.exe"] = "x64dbg",
        ["x32dbg.exe"] = "x32dbg",
        ["windbg.exe"] = "WinDbg",
        ["cdb.exe"] = "WinDbg",
        ["rider.exe"] = "JetBrains Rider",
        ["androidstudio.exe"] = "Android Studio",
        ["datagrip64.exe"] = "DataGrip",
        ["phpstorm64.exe"] = "PhpStorm",
        ["rubymine64.exe"] = "RubyMine",
        ["atom.exe"] = "Atom",
        ["brackets.exe"] = "Brackets",
        ["hbuilderx.exe"] = "HBuilderX",
        ["robloxstudiobeta.exe"] = "Roblox Studio",
        ["robloxstudio.exe"] = "Roblox Studio",
    };

    /// <summary>Executable name (lower case) -> friendly browser name. Reported as "browsing" (or "youtube" when watching a YouTube video).</summary>
    public static readonly Dictionary<string, string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome.exe"] = "Google Chrome",
        ["msedge.exe"] = "Microsoft Edge",
        ["firefox.exe"] = "Firefox",
        ["zen.exe"] = "Zen Browser",
        ["brave.exe"] = "Brave",
        ["opera.exe"] = "Opera",
        ["vivaldi.exe"] = "Vivaldi",
        ["arc.exe"] = "Arc",
        ["waterfox.exe"] = "Waterfox",
        ["librewolf.exe"] = "LibreWolf",
        ["floorp.exe"] = "Floorp",
        ["thorium.exe"] = "Thorium",
        ["chromium.exe"] = "Chromium",
        ["browser.exe"] = "Yandex Browser",
        ["duckduckgo.exe"] = "DuckDuckGo",
        ["mullvadbrowser.exe"] = "Mullvad Browser",
        ["palemoon.exe"] = "Pale Moon",
        ["basilisk.exe"] = "Basilisk",
        ["midori.exe"] = "Midori",
        ["supermium.exe"] = "Supermium",
        ["comet.exe"] = "Comet",
        ["dia.exe"] = "Dia",
        ["helium.exe"] = "Helium",
    };

    /// <summary>Executable name (lower case) -> friendly game name. Used for games outside of Steam.</summary>
    public static readonly Dictionary<string, string> KnownGames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["minecraft.exe"] = "Minecraft",
        ["osu!.exe"] = "osu!",
        ["osu!.exe"] = "osu!",
        ["among us.exe"] = "Among Us",
        ["amongus.exe"] = "Among Us",
        ["cs2.exe"] = "Counter-Strike 2",
        ["csgo.exe"] = "Counter-Strike: Global Offensive",
        ["gmod.exe"] = "Garry's Mod",
        ["hl.exe"] = "Half-Life",
        ["terraria.exe"] = "Terraria",
        ["fortniteclient-win64-shipping.exe"] = "Fortnite",
        ["valorant-win64-shipping.exe"] = "Valorant",
        ["palworld-win64-shipping.exe"] = "Palworld",
        ["hytale.exe"] = "Hytale",
        ["tarkov.exe"] = "Escape from Tarkov",
        ["escapefromtarkov.exe"] = "Escape from Tarkov",
        ["rust.exe"] = "Rust",
        ["dayz.exe"] = "DayZ",
        ["ark.exe"] = "ARK: Survival Evolved",
        ["rocketleague.exe"] = "Rocket League",
        ["r6.exe"] = "Rainbow Six Siege",
        ["cyberpunk2077.exe"] = "Cyberpunk 2077",
        ["witcher3.exe"] = "The Witcher 3",
        ["skyrimspecialedition.exe"] = "Skyrim Special Edition",
        ["starfield.exe"] = "Starfield",
        ["eldenring.exe"] = "Elden Ring",
        ["minecraftlauncher.exe"] = "Minecraft Launcher",
        ["javaw.exe"] = "Minecraft",
    };

    /// <summary>
    /// Executables that are never reported as a game. Covers system processes, browsers,
    /// launchers, chat/music clients and common system agents.
    /// </summary>
    public static readonly HashSet<string> NeverGames = new(StringComparer.OrdinalIgnoreCase)
    {
        // windows core
        "system", "system idle process", "registry", "memory compression", "smss.exe", "csrss.exe",
        "wininit.exe", "winlogon.exe", "services.exe", "lsass.exe", "svchost.exe", "fontdrvhost.exe",
        "dwm.exe", "sihost.exe", "ctfmon.exe", "spoolsv.exe", "taskhostw.exe", "wudfhost.exe",
        "runtimebroker.exe", "searchhost.exe", "searchapp.exe", "startmenuexperiencehost.exe",
        "shellexperiencehost.exe", "textinputhost.exe", "lockapp.exe", "logonui.exe", "winlogon.exe",
        "applicationframehost.exe", "backgroundtaskhost.exe", "dllhost.exe", "rundll32.exe",
        "conhost.exe", "openconsole.exe", "wslservice.exe", "wsl.exe", "wslhost.exe", "bash.exe",
        "windowsterminal.exe", "pwsh.exe", "powershell.exe", "cmd.exe", "regedit.exe", "taskmgr.exe",
        "msconfig.exe", "explorer.exe", "dllhost.exe", "msedgewebview2.exe", "webviewhost.exe",
        "widgets.exe", "phoneexperiencehost.exe", "crossdevicecrosstalkapp.exe", "mousocoreworker.exe",
        "audiodg.exe", "wudfhost.exe", "wmiprvse.exe", "wmiapsrv.exe", "wmiprvse.exe",
        // media players and sound tools
        "vlc.exe", "foobar2000.exe", "foobar2000_x64.exe", "aimp.exe", "aimp3.exe", "aimp4.exe",
        "potplayermini.exe", "potplayermini64.exe", "mpv.exe", "mpc-hc.exe", "mpc-hc64.exe",
        "wplayer.exe", "musicbee.exe", "deezer.exe", "tidal.exe", "audirvana.exe", "foobar2000b.exe",
        "rtkaudiocontrol.exe", "rtkuwp.exe", "rtkaudioservice.exe", "rtksaudiodesign.exe",
        "realtekconsole.exe", "nircmd.exe", "soundvolumeviewer.exe", "volumecontrol.exe",
        // windows shells, panels and utilities
        "systemsettings.exe", "immersivecontrolpanel.exe", "shellexperiencehost.exe",
        "snippingtool.exe", "screenclippinghost.exe", "magnify.exe", "narrator.exe",
        "osk.exe", "touchkeyboard.exe", "peopleexperiencehost.exe", "yourphone.exe",
        "phoneexperiencehost.exe", "mixedreality.exe", "activationclient.exe", "setuphost.exe",
        "dfrgui.exe", "displayswitch.exe", "colorcpl.exe", "mouseproperties.exe",
        "infocard.exe", "everythings.exe", "powertoys.exe", "autohotkey.exe", "ahk.exe",
        "listary.exe", "utorrent.exe", "qbittorrent.exe", "transmission.exe", "deluge.exe",
        "7zfm.exe", "winrar.exe", "winzip.exe", "nanaZip.exe", "tabbrowser.exe", "lightning.exe",
        // browsers and helpers
        "chrome.exe", "msedge.exe", "firefox.exe", "zen.exe", "brave.exe", "opera.exe", "vivaldi.exe",
        "arc.exe", "waterfox.exe", "librewolf.exe", "floorp.exe", "thorium.exe", "chromium.exe",
        "browser.exe", "duckduckgo.exe", "mullvadbrowser.exe", "palemoon.exe", "basilisk.exe",
        "midori.exe", "supermium.exe", "comet.exe", "dia.exe", "helium.exe",
        "thunderbird.exe", "outlook.exe", "olk.exe", "zoom.exe", "discord.exe", "slack.exe",
        "telegram.exe", "signal.exe", "whatsapp.exe", "spotify.exe", "steam.exe", "steamwebhelper.exe",
        "gameoverlayui.exe", "steamerrorreporter.exe", "steamservice.exe", "epicgameslauncher.exe",
        "epicwebhelper.exe", "battle.net.exe", "bnet.exe", "origin.exe", "eadesktop.exe",
        "ubisoftconnect.exe", "upc.exe", "riotclientservices.exe", "riotclientux.exe",
        "galaxyclient.exe", "itch.exe", "obs64.exe", "obs32.exe", "nvidia overlay.exe",
        "nvidiaapp.exe", "geforceexperience.exe", "amdsoftware.exe", "amdrsserv.exe",
        "armourycrusader.exe", "asusthelper.exe", "razercentral.exe", "razer synapse.exe",
        "rtroggervrserver.exe", "wallpaperengine.exe", "lightshot.exe", "sharex.exe", "powertoys.exe",
        // coding / dev / infra
        "code.exe", "code - insiders.exe", "devenv.exe", "studio64.exe", "dnspy.exe", "node.exe",
        "python.exe", "pythonw.exe", "py.exe", "java.exe", "javaw.exe", "dotnet.exe", "git.exe",
        "git-bash.exe", "bash.exe", "ssh.exe", "cargo.exe", "rustc.exe", "go.exe", "ruby.exe",
        "perl.exe", "php.exe", "cmd.exe", "docker desktop.exe", "com.docker.backend.exe",
        "com.docker.proxy.exe", "vmmem.exe", "vmmemWSL.exe", "vmware.exe", "vmware-vmx.exe",
        "virtualbox.exe", "vboxheadless.exe", "vboxservice.exe", "vmcompute.exe", "vmwp.exe",
        "mstsc.exe", "putty.exe", "winscp.exe", "filezilla.exe", "adb.exe", "scrcpy.exe",
        "code helper.exe", "crashpad_handler.exe", "applicationframehost.exe",
        // roblox client is handled by the dedicated roblox tracker
        "robloxplayerbeta.exe",
        // system utilities that own a window
        "control.exe", "mmc.exe", "taskmgr.exe", "perfmon.exe", "resmon.exe", "cleanmgr.exe",
        "diskmgmt.msc", "devmgmt.msc", "eventvwr.msc", "services.msc", "compmgmt.msc",
        "optionalfeatures.exe", "appwiz.cpl", "inetcpl.cpl", "timedate.cpl", "desk.cpl",
        "rundll32.exe", "msiexec.exe", "setup.exe", "install.exe", "unins000.exe", "updater.exe",
        "vcredist_x64.exe", "vc_redist.x64.exe", "dotnetfx.exe", "oalinst.exe", "cmdhost.exe",
        "defaultbrowser.exe", "microsoftedgeupdate.exe", "onedrive.exe", "dropbox.exe",
        "googledrivefs.exe", "boxdrive.exe", "nutstore.exe", "cloudbackup.exe", "youda.exe",
    };

    /// <summary>Window titles that indicate a system UI surface rather than a real application window.</summary>
    public static readonly string[] DeniedWindowTitleFragments =
    {
        "Program Manager",
        "Settings",
        "Windows Security",
        "Microsoft Text Input Application",
        "Search",
        "Control Panel",
        "Taskbar",
        "Start",
        "Notification",
        "Volume Mixer",
        "Calendar",
        "Clock",
        "Registry Editor",
        "Windows Explorer",
        "Press Win",
        "How do you want to open",
        "Default Apps",
        "Color",
        "System",
        "Loading",
        "Fluxer",
        "Discord",
        "Steam",
    };
}
