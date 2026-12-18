using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace HalfLifeModelViewer.GUI.Services;

/// <summary>点击设置页注册按钮后的结果。</summary>
internal readonly record struct MdlAssociationResult(bool ThumbnailRegistered, bool IsEffectiveDefault);

/// <summary>
/// 按当前用户的 HKCU 注册 .mdl 打开方式与资源管理器缩略图，供设置页按钮和便携版使用。
/// 不写受系统保护的 UserChoice；若 Windows 仍选择其他程序，需要用户在默认应用设置中确认。
/// </summary>
internal static class MdlAssociationService
{
    private const string ProgId = "HalfLifeModelViewerNext.mdl";
    private const string AppRegistrationName = "HalfLifeModelViewer-Next";
    private const string AppDisplayName = "HalfLife Model Viewer Next";
    private const string FileTypeName = "Half-Life StudioModel";
    private const string AppDescription = "Viewer and editor for GoldSrc StudioModel (.mdl) files";
    private const string ThumbnailClsid = "{507aeaaa-1c07-42b0-bc09-213f4ee640b8}";
    private const string ThumbnailHandlerKey = "{e357fccd-a995-4576-b01f-234630154e96}";
    private const string ThumbnailDllName = "GoldSrcModelThumbnailProvider64.dll";
    private const string ClassesRoot = @"Software\Classes";
    private const string MdlExtension = ".mdl";

    private const uint ShcneAssocChanged = 0x08000000;
    private const uint ShcnfIdList = 0x0000;
    private const int AssocStrExecutable = 2;

    /// <summary>注册当前正在运行的程序及其旁边的缩略图 DLL。</summary>
    public static MdlAssociationResult Register()
    {
        string? executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            throw new InvalidOperationException("Unable to determine the path of the running application.");
        }

        return Register(executablePath);
    }

    /// <summary>用指定的可执行文件路径执行注册；便于测试在临时安装目录验证完整写入。</summary>
    internal static MdlAssociationResult Register(string executablePath)
    {
        string exePath = Path.GetFullPath(executablePath);
        if (!File.Exists(exePath))
        {
            throw new FileNotFoundException("The application executable to register was not found.", exePath);
        }

        string exeDirectory = Path.GetDirectoryName(exePath)
            ?? throw new InvalidOperationException("The application directory could not be determined.");
        string exeFileName = Path.GetFileName(exePath);
        string quotedExe = $"\"{exePath}\"";
        string openCommand = $"{quotedExe} \"%1\"";
        string iconLocation = $"{quotedExe},0";
        string iconResource = $"{exePath},0";
        string progIdKey = $@"{ClassesRoot}\{ProgId}";
        string applicationsKey = $@"{ClassesRoot}\Applications\{exeFileName}";
        string capabilitiesKey = $@"Software\{AppRegistrationName}\Capabilities";

        // 1. 文件类型与「打开方式」：注册为可选项，并让未受 UserChoice 保护的环境直接使用本程序。
        SetString(progIdKey, string.Empty, FileTypeName);
        SetString(progIdKey, "FriendlyTypeName", FileTypeName);
        SetString($@"{progIdKey}\DefaultIcon", string.Empty, iconLocation);
        SetString($@"{progIdKey}\shell\open\command", string.Empty, openCommand);

        SetString($@"{ClassesRoot}\{MdlExtension}", string.Empty, ProgId);
        SetString($@"{ClassesRoot}\{MdlExtension}\OpenWithProgids", ProgId, string.Empty);

        SetString(applicationsKey, "FriendlyAppName", AppDisplayName);
        SetString($@"{applicationsKey}\DefaultIcon", string.Empty, iconLocation);
        SetString($@"{applicationsKey}\shell\open\command", string.Empty, openCommand);
        SetString($@"{applicationsKey}\SupportedTypes", MdlExtension, string.Empty);

        // 2. Windows 设置、「默认应用」与「打开方式」列表使用的注册入口。
        SetString(capabilitiesKey, "ApplicationName", AppDisplayName);
        SetString(capabilitiesKey, "ApplicationDescription", AppDescription);
        SetString(capabilitiesKey, "ApplicationIcon", iconResource);
        SetString($@"{capabilitiesKey}\FileAssociations", MdlExtension, ProgId);
        SetString(@"Software\RegisteredApplications", AppRegistrationName, capabilitiesKey);

        // 3. 缩略图 COM 组件必须与可执行文件一起分发。缺失时仍可注册打开方式，并由界面给出警告。
        string thumbnailDll = Path.Combine(exeDirectory, ThumbnailDllName);
        bool hasThumbnailProvider = File.Exists(thumbnailDll);
        if (hasThumbnailProvider)
        {
            string clsidKey = $@"{ClassesRoot}\CLSID\{ThumbnailClsid}";
            SetString(clsidKey, string.Empty, "GoldSrc Model Thumbnail Provider");
            SetDword(clsidKey, "DisableProcessIsolation", 1);
            SetString($@"{clsidKey}\InProcServer32", string.Empty, thumbnailDll);
            SetString($@"{clsidKey}\InProcServer32", "ThreadingModel", "Apartment");

            // 只挂在本程序的 ProgID / Applications 条目下，跟随默认应用选择生效。
            SetString($@"{progIdKey}\ShellEx\{ThumbnailHandlerKey}", string.Empty, ThumbnailClsid);
            SetString($@"{applicationsKey}\ShellEx\{ThumbnailHandlerKey}", string.Empty, ThumbnailClsid);
            RemoveLegacyExtensionThumbnailRegistration();
        }

        SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero);
        return new MdlAssociationResult(hasThumbnailProvider, IsExecutableDefaultForMdl(exePath));
    }

    /// <summary>打开 Windows「默认应用」设置；Windows 10/11 在已有 UserChoice 时需要用户在这里确认。</summary>
    public static bool TryOpenDefaultAppsSettings()
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo("ms-settings:defaultapps")
            {
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("MdlAssociationService.TryOpenDefaultAppsSettings", ex);
            return false;
        }
    }

    /// <summary>
    /// 上游 regsvr32 注册会在扩展名级 .mdl\ShellEx 写同一个 CLSID，导致其他默认程序也调用它。
    /// 本程序注册缩略图时迁移掉这个值；仅当值仍等于本 CLSID 时才删除，不碰其他处理器。
    /// </summary>
    private static void RemoveLegacyExtensionThumbnailRegistration()
    {
        const string shellExKey = $@"{ClassesRoot}\{MdlExtension}\ShellEx";
        const string handlerKey = $@"{shellExKey}\{ThumbnailHandlerKey}";

        using (RegistryKey? handler = Registry.CurrentUser.OpenSubKey(handlerKey, writable: false))
        {
            if (handler?.GetValue(string.Empty) is not string existing
                || !string.Equals(existing, ThumbnailClsid, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            using RegistryKey? writable = Registry.CurrentUser.OpenSubKey(handlerKey, writable: true);
            writable?.DeleteValue(string.Empty, throwOnMissingValue: false);
        }

        DeleteKeyIfEmpty(handlerKey);
        DeleteKeyIfEmpty(shellExKey);
    }

    private static void DeleteKeyIfEmpty(string subKey)
    {
        bool isEmpty;
        using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(subKey, writable: false))
        {
            isEmpty = key is not null && key.ValueCount == 0 && key.SubKeyCount == 0;
        }

        if (!isEmpty)
        {
            return;
        }

        try
        {
            Registry.CurrentUser.DeleteSubKey(subKey, throwOnMissingSubKey: false);
        }
        catch (InvalidOperationException)
        {
            // 检查与删除之间键被其他进程重新写入时保持原样。
        }
    }

    private static void SetString(string subKey, string valueName, string value)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(subKey, writable: true)
            ?? throw new InvalidOperationException($"Unable to create registry key HKCU\\{subKey}.");
        key.SetValue(valueName, value, RegistryValueKind.String);
    }

    private static void SetDword(string subKey, string valueName, int value)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(subKey, writable: true)
            ?? throw new InvalidOperationException($"Unable to create registry key HKCU\\{subKey}.");
        key.SetValue(valueName, value, RegistryValueKind.DWord);
    }

    private static bool IsExecutableDefaultForMdl(string executablePath)
    {
        uint length = 1024;
        var buffer = new StringBuilder((int)length);
        int hr = AssocQueryStringW(0, AssocStrExecutable, MdlExtension, null, buffer, ref length);
        if (hr != 0 || buffer.Length == 0)
        {
            return false;
        }

        try
        {
            return string.Equals(Path.GetFullPath(buffer.ToString()), executablePath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int AssocQueryStringW(
        uint flags,
        int str,
        string? pszAssoc,
        string? pszExtra,
        [Out] StringBuilder pszOut,
        ref uint pcchOut);
}
