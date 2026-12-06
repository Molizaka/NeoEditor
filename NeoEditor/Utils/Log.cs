using UnityModManagerNet;
using System;

namespace NeoEditor
{
    /// <summary>
    /// 统一日志出口：全部走 UMM 的 Logger（写入 UnityModManager/Log.txt），
    /// 项目规范禁止 Console.WriteLine。
    /// </summary>
    internal static class Log
    {
        private static UnityModManager.ModEntry.ModLogger _logger;

        internal static void Init(UnityModManager.ModEntry modEntry)
        {
            _logger = modEntry != null ? modEntry.Logger : null;
        }

        internal static void Info(string message)
        {
            if (_logger != null) _logger.Log(message);
        }

        internal static void Warn(string message)
        {
            if (_logger != null) _logger.Warning(message);
        }

        internal static void Error(string message)
        {
            if (_logger != null) _logger.Error(message);
        }

        internal static void Exception(string context, Exception ex)
        {
            if (_logger == null) return;
            _logger.Error(context);
            _logger.LogException(ex);
        }
    }
}
