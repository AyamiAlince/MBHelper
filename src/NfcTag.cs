// Read-only interface to the Honor touchpad NFC dynamic tag (ACPI\NTAG0001)
// via SpbNfcDriver.sys (\\.\SPBNFCDRIVER).
//
// Protocol summary (from SpbNfcDriver.sys 20.6.0.8):
//   - CreateFile("\\.\SPBNFCDRIVER", GENERIC_READ | GENERIC_WRITE, ...)
//   - IOCTL 0x04001c00 (0 bytes in/out): opens \Device\RESOURCE_HUB\<ConnectionId>
//   - IOCTL 0x04001c04 (0 bytes in/out): closes the SPB/I2C target
//   - WriteFile (len == 2 only): selects I2C register/block address safely
//   - ReadFile: raw pass-through I2C read from the NTAG chip
//   - Writes with len > 2 are gated by the vendor driver's command filter (BCrypt SHA-256).
//
// Strictly C# 5 / .NET Framework 4.8 compatible (shared with MBHelper.Settings.csproj).

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace MBHelper
{
    public class NfcProbeResult
    {
        public bool HardwarePresent;
        public bool DeviceOpened;
        public bool TargetOpened;
        public string Error;
        public string UidHex;
        public string RawDumpHex;
        public string NdefSummary;
        public string Note;
    }

    public static class NfcTag
    {
        public const string DevicePath = @"\\.\SPBNFCDRIVER";
        public const uint IOCTL_SPB_OPEN = 0x04001c00;
        public const uint IOCTL_SPB_CLOSE = 0x04001c04;

        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint OPEN_EXISTING = 3;
        private const int INVALID_HANDLE_VALUE = -1;
        private const string AcpiEnumKey = @"SYSTEM\CurrentControlSet\Enum\ACPI\NTAG0001";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            IntPtr hDevice,
            uint dwIoControlCode,
            IntPtr lpInBuffer,
            uint nInBufferSize,
            IntPtr lpOutBuffer,
            uint nOutBufferSize,
            out uint lpBytesReturned,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            IntPtr hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(
            IntPtr hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToRead,
            out uint lpNumberOfBytesRead,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        public static bool IsHardwarePresent()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(AcpiEnumKey, false))
                {
                    if (key == null) return false;
                    string[] subKeys = key.GetSubKeyNames();
                    return subKeys != null && subKeys.Length > 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static NfcProbeResult Probe()
        {
            NfcProbeResult res = new NfcProbeResult();
            res.HardwarePresent = IsHardwarePresent();
            res.Error = "";
            res.UidHex = "";
            res.RawDumpHex = "";
            res.NdefSummary = "";
            res.Note = "";

            if (!res.HardwarePresent)
            {
                res.Note = "Устройство ACPI\\NTAG0001 не найдено в системе.";
                return res;
            }

            IntPtr handle = CreateFile(
                DevicePath,
                GENERIC_READ | GENERIC_WRITE,
                0,
                IntPtr.Zero,
                OPEN_EXISTING,
                0,
                IntPtr.Zero);

            if (handle == IntPtr.Zero || handle == new IntPtr(INVALID_HANDLE_VALUE))
            {
                int err = Marshal.GetLastWin32Error();
                res.Error = "CreateFile(\\\\.\\SPBNFCDRIVER) ошибка Win32: " + err + " (0x" + err.ToString("X") + ")";
                if (err == 5)
                    res.Note = "Доступ запрещён (возможно, требуются права администратора или устройство занято службой Honor).";
                else if (err == 2 || err == 3)
                    res.Note = "Драйвер SpbNfcDriver не запущен или символьная ссылка отсутствует.";
                return res;
            }

            res.DeviceOpened = true;
            bool targetOpened = false;

            try
            {
                uint returned;
                bool ok = DeviceIoControl(
                    handle,
                    IOCTL_SPB_OPEN,
                    IntPtr.Zero,
                    0,
                    IntPtr.Zero,
                    0,
                    out returned,
                    IntPtr.Zero);

                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    res.Error = "IOCTL 0x04001c00 (OPEN) ошибка Win32: " + err + " (0x" + err.ToString("X") + ")";
                    res.Note = "Символьная ссылка драйвера открыта, но открыть I2C target (RESOURCE_HUB) не удалось.";
                    return res;
                }

                targetOpened = true;
                res.TargetOpened = true;

                // Safe read-only dump: 16-bit big-endian BYTE offsets 0x00..0xA0 (11 x 16 bytes = 176 bytes).
                // Each select uses strictly a 2-byte WriteFile (allowed unconditionally by SpbNfcDriver).
                StringBuilder dump = new StringBuilder();
                MemoryStream userMem = new MemoryStream();
                int chunksRead = 0;
                int lastErr = 0;
                string ccSummary = "";

                for (int off = 0x00; off < 0xB0; off += 16)
                {
                    byte[] data;
                    int ioErr;
                    if (!ReadBytesAt(handle, off, 16, out data, out ioErr))
                    {
                        lastErr = ioErr;
                        dump.AppendLine(string.Format("0x{0:X2}: <ошибка чтения Win32 {1} (0x{1:X})>", off, ioErr));
                        if (off == 0x00)
                        {
                            // Fallback: try direct ReadFile without 2-byte select
                            int rawErr;
                            if (TryRawRead(handle, 16, out data, out rawErr))
                            {
                                dump.AppendLine("0x00 (raw): " + FormatHexRow(data));
                                res.UidHex = ExtractUidHex(data);
                                ccSummary = ParseCapabilityContainer(data);
                                chunksRead++;
                            }
                            else
                            {
                                res.Error = "Ошибка чтения I2C по адресу 0x00: Win32 " + ioErr + " (0x" + ioErr.ToString("X") + "), raw: " + rawErr;
                            }
                        }
                        break;
                    }

                    chunksRead++;
                    dump.AppendLine(string.Format("0x{0:X2}: {1}", off, FormatHexRow(data)));

                    if (off == 0x00)
                    {
                        res.UidHex = ExtractUidHex(data);
                        ccSummary = ParseCapabilityContainer(data);
                    }
                    else
                    {
                        userMem.Write(data, 0, data.Length);
                    }
                }

                res.RawDumpHex = dump.ToString().TrimEnd('\r', '\n');

                if (userMem.Length > 0)
                {
                    res.NdefSummary = ParseNdefSummary(userMem.ToArray());
                }

                if (chunksRead > 0 && string.IsNullOrEmpty(res.Error))
                {
                    string prefix = string.IsNullOrEmpty(ccSummary) ? "" : ccSummary + " | ";
                    res.Note = prefix + "Прочитано: " + (chunksRead * 16) + " Б (только чтение; запись >2 Б ограничена фильтром SpbNfcDriver).";
                }
                else if (chunksRead > 0 && lastErr != 0)
                {
                    res.Note = "Частичное чтение (" + (chunksRead * 16) + " Б), останов на ошибке Win32 " + lastErr + ".";
                }
                else if (string.IsNullOrEmpty(res.Note))
                {
                    res.Note = "Target I2C открыт и корректно закрыт, но чип не вернул данные (возможно, другой формат команды I2C или питание метки выключено).";
                }
            }
            catch (Exception ex)
            {
                res.Error = ex.GetType().Name + ": " + ex.Message;
            }
            finally
            {
                if (targetOpened)
                {
                    try
                    {
                        uint ignored;
                        DeviceIoControl(
                            handle,
                            IOCTL_SPB_CLOSE,
                            IntPtr.Zero,
                            0,
                            IntPtr.Zero,
                            0,
                            out ignored,
                            IntPtr.Zero);
                    }
                    catch { }
                }
                CloseHandle(handle);
            }

            return res;
        }

        private static bool ReadBytesAt(IntPtr handle, int byteOffset, int count, out byte[] data, out int err)
        {
            data = null;
            err = 0;

            // Strictly 2-byte big-endian I2C byte-offset select (unconditionally allowed by SpbNfcDriver sub_140003160).
            byte[] select = new byte[] { (byte)((byteOffset >> 8) & 0xFF), (byte)(byteOffset & 0xFF) };
            uint written;
            if (!WriteFile(handle, select, 2, out written, IntPtr.Zero))
            {
                err = Marshal.GetLastWin32Error();
                return false;
            }

            return TryRawRead(handle, count, out data, out err);
        }

        private static bool TryRawRead(IntPtr handle, int count, out byte[] data, out int err)
        {
            data = null;
            err = 0;

            byte[] buf = new byte[count];
            uint read;
            if (!ReadFile(handle, buf, (uint)count, out read, IntPtr.Zero))
            {
                err = Marshal.GetLastWin32Error();
                return false;
            }

            if (read == 0)
            {
                err = 0;
                return false;
            }

            if (read < buf.Length)
            {
                byte[] trimmed = new byte[read];
                Array.Copy(buf, 0, trimmed, 0, (int)read);
                data = trimmed;
            }
            else
            {
                data = buf;
            }
            return true;
        }

        private static string ExtractUidHex(byte[] block0)
        {
            if (block0 == null || block0.Length < 7) return "";
            // 7-byte UID at bytes 0x00..0x06.
            StringBuilder sb = new StringBuilder(21);
            for (int i = 0; i < 7; i++)
            {
                if (i > 0) sb.Append(':');
                sb.Append(block0[i].ToString("X2"));
            }
            return sb.ToString();
        }

        private static string ParseCapabilityContainer(byte[] block0)
        {
            if (block0 == null || block0.Length < 16) return "";
            // NFC Forum Type 2 Tag Capability Container at bytes 0x0C..0x0F.
            if (block0[12] != 0xE1) return "";
            int maj = (block0[13] >> 4) & 0x0F;
            int min = block0[13] & 0x0F;
            int bytesCap = block0[14] * 8;
            string access = block0[15] == 0x00 ? "R/W" : "0x" + block0[15].ToString("X2");
            return string.Format("NFC Forum Type 2 v{0}.{1}, {2} Б ({3})", maj, min, bytesCap, access);
        }

        private static string FormatHexRow(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            StringBuilder sb = new StringBuilder(data.Length * 3 + data.Length + 2);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(data[i].ToString("X2"));
            }
            sb.Append("  ");
            for (int i = 0; i < data.Length; i++)
            {
                byte b = data[i];
                sb.Append(b >= 0x20 && b <= 0x7E ? (char)b : '.');
            }
            return sb.ToString();
        }

        private static string ParseNdefSummary(byte[] userMem)
        {
            if (userMem == null || userMem.Length < 3) return "";

            int i = 0;
            while (i < userMem.Length)
            {
                byte tag = userMem[i++];
                if (tag == 0x00) continue;      // NULL TLV
                if (tag == 0xFE) break;         // Terminator TLV
                if (i >= userMem.Length) break;

                int len = userMem[i++];
                if (len == 0xFF)
                {
                    if (i + 1 >= userMem.Length) break;
                    len = (userMem[i] << 8) | userMem[i + 1];
                    i += 2;
                }

                if (tag == 0x03 && len > 0 && i + len <= userMem.Length)
                {
                    byte[] msg = new byte[len];
                    Array.Copy(userMem, i, msg, 0, len);
                    return DecodeNdefMessage(msg);
                }

                i += len;
            }

            return "";
        }

        private static string DecodeNdefMessage(byte[] msg)
        {
            StringBuilder sb = new StringBuilder();
            int pos = 0;

            while (pos < msg.Length)
            {
                byte header = msg[pos++];
                bool shortRecord = (header & 0x10) != 0;
                bool hasIdLen = (header & 0x08) != 0;
                int tnf = header & 0x07;
                bool me = (header & 0x40) != 0;

                if (pos >= msg.Length) break;
                int typeLen = msg[pos++];

                int payloadLen;
                if (shortRecord)
                {
                    if (pos >= msg.Length) break;
                    payloadLen = msg[pos++];
                }
                else
                {
                    if (pos + 3 >= msg.Length) break;
                    payloadLen = (msg[pos] << 24) | (msg[pos + 1] << 16) | (msg[pos + 2] << 8) | msg[pos + 3];
                    pos += 4;
                }

                int idLen = 0;
                if (hasIdLen)
                {
                    if (pos >= msg.Length) break;
                    idLen = msg[pos++];
                }

                if (payloadLen < 0 || pos + typeLen + idLen + payloadLen > msg.Length) break;

                string typeStr = Encoding.ASCII.GetString(msg, pos, typeLen);
                pos += typeLen + idLen;

                string item = null;
                if (tnf == 0x01 && typeStr == "U" && payloadLen >= 1)
                {
                    byte prefixCode = msg[pos];
                    string rest = Encoding.UTF8.GetString(msg, pos + 1, payloadLen - 1);
                    item = "URI: " + GetUriPrefix(prefixCode) + rest;
                }
                else if (tnf == 0x01 && typeStr == "T" && payloadLen >= 1)
                {
                    byte status = msg[pos];
                    int langLen = status & 0x3F;
                    bool utf16 = (status & 0x80) != 0;
                    if (1 + langLen <= payloadLen)
                    {
                        Encoding enc = utf16 ? Encoding.Unicode : Encoding.UTF8;
                        string text = enc.GetString(msg, pos + 1 + langLen, payloadLen - 1 - langLen);
                        item = "Text: " + text;
                    }
                }
                else if (tnf == 0x02 && payloadLen >= 0)
                {
                    item = string.Format("MIME: {0} ({1} B)", typeStr, payloadLen);
                }
                else
                {
                    item = string.Format("Record (TNF={0}, Type={1}, {2} B)", tnf, typeStr, payloadLen);
                }

                if (item != null)
                {
                    if (sb.Length > 0) sb.AppendLine();
                    sb.Append(item);
                }

                pos += payloadLen;
                if (me) break;
            }

            return sb.ToString();
        }

        private static string GetUriPrefix(byte code)
        {
            switch (code)
            {
                case 0x01: return "http://www.";
                case 0x02: return "https://www.";
                case 0x03: return "http://";
                case 0x04: return "https://";
                case 0x05: return "tel:";
                case 0x06: return "mailto:";
                default: return "";
            }
        }
    }
}
