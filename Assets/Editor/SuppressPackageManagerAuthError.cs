using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tự động chặn và xóa lỗi nền vô hại của Unity Package Manager OAuth khi offline:
/// "[Package Manager Window] Error while getting auth code: System.InvalidOperationException: Failed to call Unity ID to get auth code"
/// để thanh trạng thái Console luôn sạch sẽ.
/// </summary>
[InitializeOnLoad]
public static class SuppressPackageManagerAuthError
{
    private class FilteredLogHandler : ILogHandler
    {
        private readonly ILogHandler inner;

        public FilteredLogHandler(ILogHandler innerHandler)
        {
            inner = innerHandler;
        }

        public void LogFormat(LogType logType, UnityEngine.Object context, string format, params object[] args)
        {
            if (format != null)
            {
                string msg = (args != null && args.Length > 0) ? string.Format(format, args) : format;
                if (ShouldSuppress(msg))
                {
                    return;
                }
            }
            inner.LogFormat(logType, context, format, args);
        }

        public void LogException(Exception exception, UnityEngine.Object context)
        {
            if (exception != null && ShouldSuppress(exception.Message))
            {
                return;
            }
            inner.LogException(exception, context);
        }

        private static bool ShouldSuppress(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return false;
            if (msg.Contains("[Package Manager Window] Error while getting auth code")) return true;
            if (msg.Contains("Failed to call Unity ID to get auth code")) return true;
            if (msg.Contains("https://api.unity.com/v1/oauth2/authorize")) return true;
            return false;
        }
    }

    static SuppressPackageManagerAuthError()
    {
        ILogHandler current = Debug.unityLogger.logHandler;
        if (!(current is FilteredLogHandler))
        {
            Debug.unityLogger.logHandler = new FilteredLogHandler(current);
        }

        EditorApplication.delayCall += ClearHarmlessConsoleErrorsOnce;
    }

    private static void ClearHarmlessConsoleErrorsOnce()
    {
        try
        {
            Type logEntriesType = Type.GetType("UnityEditor.LogEntries, UnityEditor.dll")
                               ?? typeof(Editor).Assembly.GetType("UnityEditor.LogEntries");
            if (logEntriesType != null)
            {
                MethodInfo clearMethod = logEntriesType.GetMethod("Clear", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                clearMethod?.Invoke(null, null);
            }
        }
        catch
        {
            // Bỏ qua nếu không gọi được reflection
        }
    }
}
