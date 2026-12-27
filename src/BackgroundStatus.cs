#nullable enable
using System;
using System.Threading;

namespace Melvor2MultiSkillMod.Automation
{
    internal static class BackgroundStatus
    {
        private static long _sleepGuardTicks;
        private static long _offlineGuardTicks;
        private static long _backupTicks;
        private static int _backups;
        private static int _unreadableSaves;
        private static string _lastBackupNote = string.Empty;

        internal static DateTime SleepGuardAt
        {
            get => new(Interlocked.Read(ref _sleepGuardTicks));
            set => Interlocked.Exchange(ref _sleepGuardTicks, value.Ticks);
        }

        internal static DateTime OfflineGuardAt
        {
            get => new(Interlocked.Read(ref _offlineGuardTicks));
            set => Interlocked.Exchange(ref _offlineGuardTicks, value.Ticks);
        }

        internal static (DateTime At, int Count) Backups => (new(Interlocked.Read(ref _backupTicks)), Volatile.Read(ref _backups));
        internal static int UnreadableSaveCount => Volatile.Read(ref _unreadableSaves);
        internal static string LastBackupNote => Volatile.Read(ref _lastBackupNote);

        internal static void SetBackups(DateTime newest, int retained)
        {
            Volatile.Write(ref _backups, retained);
            Interlocked.Exchange(ref _backupTicks, newest.Ticks);
        }

        internal static void SetBackupIntegrity(int unreadableSaves, string note)
        {
            Volatile.Write(ref _unreadableSaves, Math.Max(0, unreadableSaves));
            Volatile.Write(ref _lastBackupNote, note ?? string.Empty);
        }

        internal static string Time(DateTime value) => value == DateTime.MinValue ? "none this session" : $"{value:g}";
    }
}
