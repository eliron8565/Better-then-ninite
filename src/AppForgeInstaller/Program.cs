using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AppForgeInstaller;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1)
        {
            if (args[0] == "--self-test") return Checks.SelfTest();
            if (args[0] == "--ui-smoke") return Checks.UiSmoke();
            if (args[0] == "--real-install-smoke") return Checks.RealInstallSmoke().GetAwaiter().GetResult();
            if (args[0].StartsWith("--verify-selection=", StringComparison.Ordinal))
                return Checks.VerifySelection(args[0].Substring("--verify-selection=".Length));
        }
        StartUi();
        Application.Run(new MainForm(Selection.Read()));
        return 0;
    }

    internal static void StartUi()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
    }
}

internal sealed class AppItem
{
    public int Index { get; }
    public string Name { get; }
    public string PackageId { get; }
    public AppItem(int index, string name, string packageId) { Index = index; Name = name; PackageId = packageId; }

    public bool IsManual => PackageId.StartsWith("url:https://", StringComparison.OrdinalIgnoreCase);
    public string Url => PackageId.Substring("url:".Length);
    bool IsStore => PackageId.StartsWith("msstore:", StringComparison.OrdinalIgnoreCase);
    public string Id => IsStore ? PackageId.Substring("msstore:".Length) : PackageId;
    public string Source => IsStore ? "msstore" : "winget";
}

// scripts/validate-windows-catalog.cjs checks that this list matches the website.
internal static class Catalog
{
    static AppItem A(int i,string n,string p)=>new AppItem(i,n,p);
    internal static readonly AppItem[] Items={
A(0,"Google Chrome","Google.Chrome"),A(1,"Mozilla Firefox","Mozilla.Firefox"),A(2,"Microsoft Edge","Microsoft.Edge"),A(3,"Brave","Brave.Brave"),A(4,"Opera","Opera.Opera"),A(5,"Vivaldi","Vivaldi.Vivaldi"),A(6,"Discord","Discord.Discord"),A(7,"Telegram","Telegram.TelegramDesktop"),A(8,"Slack","SlackTechnologies.Slack"),A(9,"Zoom","Zoom.Zoom"),A(10,"Microsoft Teams","Microsoft.Teams"),A(11,"Steam","Valve.Steam"),A(12,"Epic Games Launcher","EpicGames.EpicGamesLauncher"),A(13,"Prism Launcher","PrismLauncher.PrismLauncher"),A(14,"Heroic Games Launcher","HeroicGamesLauncher.HeroicGamesLauncher"),A(15,"VLC media player","VideoLAN.VLC"),A(16,"Spotify","Spotify.Spotify"),A(17,"OBS Studio","OBSProject.OBSStudio"),A(18,"Audacity","Audacity.Audacity"),A(19,"HandBrake","HandBrake.HandBrake"),A(20,"Visual Studio Code","Microsoft.VisualStudioCode"),A(21,"Git","Git.Git"),A(22,"GitHub Desktop","GitHub.GitHubDesktop"),A(23,"Python 3","Python.Python.3.13"),A(24,"Node.js LTS","OpenJS.NodeJS.LTS"),A(25,"Docker Desktop","Docker.DockerDesktop"),A(26,"Postman","Postman.Postman"),A(27,"PyCharm Community","JetBrains.PyCharm.Community"),A(28,"IntelliJ IDEA Community","JetBrains.IntelliJIDEA.Community"),A(29,"Notepad++","Notepad++.Notepad++"),A(30,"Cisco Packet Tracer","url:https://www.netacad.com/learning-collections/cisco-packet-tracer"),A(31,"Blockbench","JannisX11.Blockbench"),A(32,"LibreOffice","TheDocumentFoundation.LibreOffice"),A(33,"Obsidian","Obsidian.Obsidian"),A(34,"Thunderbird","Mozilla.Thunderbird"),A(35,"Krita","KDE.Krita"),A(36,"GIMP","GIMP.GIMP.3"),A(37,"Blender","BlenderFoundation.Blender"),A(38,"Inkscape","Inkscape.Inkscape"),A(39,"ShareX","ShareX.ShareX"),A(40,"7-Zip","7zip.7zip"),A(41,"PeaZip","Giorgiotani.Peazip"),A(42,"WinRAR","RARLab.WinRAR"),A(43,"qBittorrent","qBittorrent.qBittorrent"),A(44,"FileZilla","url:https://filezilla-project.org/download.php?type=client"),A(45,"WinSCP","WinSCP.WinSCP"),A(46,"Bitwarden","Bitwarden.Bitwarden"),A(47,"KeePassXC","KeePassXCTeam.KeePassXC"),A(48,"Malwarebytes","Malwarebytes.Malwarebytes"),A(49,"PowerToys","Microsoft.PowerToys"),A(50,"Everything","voidtools.Everything"),A(51,"WizTree","AntibodySoftware.WizTree"),A(52,"Rufus","Rufus.Rufus"),A(53,"balenaEtcher","Balena.Etcher"),A(54,"MiniTool Partition Wizard","MiniTool.PartitionWizard.Free"),A(55,"HWiNFO","REALiX.HWiNFO"),A(56,"CPU-Z","CPUID.CPU-Z"),A(57,"CrystalDiskInfo","CrystalDewWorld.CrystalDiskInfo"),A(58,"AnyDesk","AnyDesk.AnyDesk"),A(59,"TeamViewer","TeamViewer.TeamViewer"),A(60,"PuTTY","PuTTY.PuTTY"),A(61,"RustDesk","url:https://github.com/rustdesk/rustdesk/releases/latest"),A(62,"Visual C++ Redistributable 2015–2022 x64","Microsoft.VCRedist.2015+.x64"),A(63,".NET Desktop Runtime 8","Microsoft.DotNet.DesktopRuntime.8"),A(64,"Java 21 (Temurin JDK)","EclipseAdoptium.Temurin.21.JDK"),A(65,"Java 17 (Temurin JDK)","EclipseAdoptium.Temurin.17.JDK"),A(66,"NVIDIA Graphics Drivers","url:https://www.nvidia.com/Download/index.aspx"),A(67,"NVIDIA App","url:https://www.nvidia.com/en-us/software/nvidia-app/"),A(68,"AMD Radeon Drivers","url:https://www.amd.com/en/support/download/drivers.html"),A(69,"AMD Software: Adrenalin Edition","url:https://www.amd.com/en/products/software/adrenalin.html"),A(70,"Free Download Manager","SoftDeluxe.FreeDownloadManager"),A(71,"Zen Browser","Zen-Team.Zen-Browser"),A(72,"LibreWolf","LibreWolf.LibreWolf"),A(73,"Floorp","Ablaze.Floorp"),A(74,"Tor Browser","TorProject.TorBrowser"),A(75,"Mullvad Browser","MullvadVPN.MullvadBrowser"),A(76,"Waterfox","Waterfox.Waterfox"),A(77,"Chromium","Hibbiki.Chromium"),A(78,"Falkon","KDE.Falkon"),A(79,"Ungoogled Chromium","eloston.ungoogled-chromium"),A(80,"Firefox ESR","Mozilla.Firefox.ESR"),A(81,"Thorium Browser","Alex313031.Thorium"),A(82,"Arc Browser","TheBrowserCompany.Arc"),A(83,"Opera GX","Opera.OperaGX"),A(84,"DuckDuckGo Browser","DuckDuckGo.DesktopBrowser"),A(85,"Proton VPN","Proton.ProtonVPN"),A(86,"Mullvad VPN","MullvadVPN.MullvadVPN"),A(87,"Proton Pass","Proton.ProtonPass"),A(88,"VeraCrypt","IDRIX.VeraCrypt"),A(89,"Cryptomator","Cryptomator.Cryptomator"),A(90,"SimpleWall","Henry++.simplewall"),A(91,"Ollama","Ollama.Ollama"),A(92,"LM Studio","ElementLabs.LMStudio"),A(93,"Jan","Jan.Jan"),A(94,"GPT4All","nomic.gpt4all"),A(95,"AnythingLLM","url:https://github.com/Mintplex-Labs/anything-llm/releases/latest"),A(96,"Claude Desktop","Anthropic.Claude"),A(97,"ChatGPT Desktop","msstore:9PLM9XGG6VKS"),A(98,"Cursor","Anysphere.Cursor"),A(99,"Windsurf","Codeium.Windsurf"),A(100,"GitHub Desktop + Copilot tools","url:https://github.com/features/copilot"),A(101,"Comet Browser","url:https://www.perplexity.ai/comet"),A(102,"PDF24 Creator","geeksoftwareGmbH.PDF24Creator"),A(103,"MCreator","url:https://mcreator.net/download"),A(104,"Minecraft Launcher","Mojang.MinecraftLauncher"),A(105,"Modrinth App","Modrinth.ModrinthApp"),A(106,"XMCL","CI010.XMinecraftLauncher"),A(107,"Amulet Editor","url:https://www.amuletmc.com/"),A(108,"Root","url:https://www.rootapp.com/"),A(109,"CurseForge","Overwolf.CurseForge"),A(110,"Fabric","url:https://fabricmc.net/use/installer/"),A(111,"NeoForge","url:https://neoforged.net/"),A(112,"Aseprite","url:https://www.aseprite.org/"),A(113,"EA app","ElectronicArts.EADesktop"),A(114,"Ubisoft Connect","Ubisoft.Connect"),A(115,"GOG GALAXY","GOG.Galaxy"),A(116,"Playnite","Playnite.Playnite"),A(117,"MSI Afterburner","url:https://www.msi.com/Landing/afterburner/graphics-cards"),A(118,"Wireshark","WiresharkFoundation.Wireshark"),A(119,"Nmap","Insecure.Nmap"),A(120,"VirtualBox","Oracle.VirtualBox"),A(121,"Burp Suite Community","PortSwigger.BurpSuite.Community"),A(122,"OWASP ZAP","url:https://www.zaproxy.org/download/"),A(123,"ComfyUI","url:https://www.comfy.org/download"),A(124,"DaVinci Resolve","url:https://www.blackmagicdesign.com/products/davinciresolve"),A(125,"CapCut","url:https://www.capcut.com/tools/desktop-video-editor"),A(126,"Kdenlive","url:https://kdenlive.org/download/"),A(127,"Godot","url:https://godotengine.org/download/"),A(128,"Unreal Engine","url:https://www.unrealengine.com/download"),A(129,"Unity Hub","url:https://unity.com/download"),A(130,"Revolt","url:https://revolt.chat/"),A(131,"Element","url:https://element.io/download"),A(132,"Mumble","url:https://www.mumble.info/downloads/"),A(134,"Guilded","url:https://www.guilded.gg/downloads"),A(135,"Anki","Anki.Anki"),A(136,"LocalSend","LocalSend.LocalSend"),A(137,"Ventoy","Ventoy.Ventoy"),A(138,"Moonlight","MoonlightGameStreamingProject.Moonlight"),A(139,"RetroArch","Libretro.RetroArch"),A(140,"EarTrumpet","File-New-Project.EarTrumpet"),A(141,"SoundSwitch","AntoineAflalo.SoundSwitch"),A(142,"FilmCraft","url:https://getartcraft.com/apps/filmcraft"),A(143,"XAMPP","url:https://www.apachefriends.org/download.html"),A(144,"OpenCode","url:https://opencode.ai/"),A(145,"Metasploit Framework","url:https://docs.metasploit.com/docs/using-metasploit/getting-started/nightly-installers.html"),A(146,"John the Ripper","url:https://www.openwall.com/john/"),A(147,"Zed","ZedIndustries.Zed"),A(148,"Kate","KDE.Kate"),A(149,"Apache NetBeans IDE","Apache.NetBeans"),A(150,"Parabolic","Nickvision.Parabolic"),A(151,"Upscayl","Upscayl.Upscayl"),A(152,"LocalAI","url:https://localai.io/"),A(153,"Eden Emulator","url:https://eden-emu.dev/downloads/"),A(154,"Odysseus AI Workspace","url:https://github.com/odysseus-dev/odysseus"),A(155,"TMOG (Task Manager OG)","url:https://tmog.org/"),A(156,"VSCodium","VSCodium.VSCodium"),A(157,"Neovim","Neovim.Neovim"),A(158,"Helix Editor","Helix.Helix"),A(159,"Filelight","KDE.Filelight"),A(160,"Pear Desktop","url:https://github.com/pear-devs/pear-desktop/releases/latest"),A(161,"Twintail Launcher","TwintailTeam.TTL"),A(162,"ONLYOFFICE Desktop Editors","ONLYOFFICE.DesktopEditors"),A(163,"Vim","url:https://www.vim.org/download.php")};
}
