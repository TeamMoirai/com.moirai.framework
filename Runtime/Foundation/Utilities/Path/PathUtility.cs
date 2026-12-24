using System;
using UnityEngine;

namespace Moirai.Atropos
{
    /// <summary>
    /// 路径相关的实用函数。
    /// </summary>
    public static class PathUtility
    {
        /// <summary>
        /// 获取符合Unity格式的路径。
        /// </summary>
        /// <example>D:\Usr\Framework\ -> D:/Usr/Framework/</example>
        public static string FormatToUnityPath(string path) => GetRegularPath(path);
        
        /// <summary>
        /// 获取符合系统文件格式的路径。
        /// </summary>
        /// <example>D:/Usr/Framework/ -> D:\Usr\Framework\</example>
        public static string FormatToSysFilePath(string path) => FormatUNCPath(path);
        
        /// <summary>
        /// 获取沙盒路径。
        /// </summary>
        /// <param name="filePath">路径。</param>
        /// <returns>沙盒路径。</returns>
        public static string GetPersistentDataPlatformPath(string filePath)
        {
            filePath =
#if UNITY_ANDROID && !UNITY_EDITOR
                Application.dataPath + "!assets" + "/" + filePath;
#else
                Application.streamingAssetsPath + "/" + filePath;
#endif
            return filePath;
        }

        /// <summary>
        /// 获取远程格式的路径（带有file:// 或 http:// 前缀）。
        /// </summary>
        /// <param name="path">原始路径。</param>
        /// <returns>远程格式路径。</returns>
        public static string GetRemotePath(string path)
        {
            string regularPath = GetRegularPath(path);
            if (regularPath == null)
            {
                return null;
            }

            return regularPath.Contains("://") ? regularPath : ("file:///" + regularPath).Replace("file:////", "file:///");
        }

        /// <summary>
        /// 从路径的末尾向前截取指定级别的目录。
        /// </summary>
        public static string TruncatePath(string fullPath, int levels)
        {
            for (int i = 0; i < levels; i++)
            {
                fullPath = System.IO.Path.GetDirectoryName(fullPath);
                if (string.IsNullOrEmpty(fullPath))
                    break;
            }

            return fullPath;
        }
        
        /// <summary>
        /// 获取一组字符串的字符级公共前缀（非目录边界裁剪）。
        /// </summary>
        /// <param name="paths">非空路径集合，元素不得为 null。</param>
        /// <returns>全部路径共享的前缀；无公共字符时返回空串，单元素时返回该元素本身。</returns>
        /// <exception cref="ArgumentNullException"><paramref name="paths"/> 为 null。</exception>
        /// <exception cref="ArgumentException"><paramref name="paths"/> 为空集合或含 null 元素。</exception>
        public static string CommonPath(string[] paths)
        {
            if (paths == null)
            {
                throw new ArgumentNullException(nameof(paths));
            }

            if (paths.Length == 0)
            {
                throw new ArgumentException("Paths collection must not be empty.", nameof(paths));
            }

            for (int i = 0; i < paths.Length; i++)
            {
                if (paths[i] == null)
                {
                    throw new ArgumentException("Paths collection must not contain null elements.", nameof(paths));
                }
            }

            string firstPath = paths[0];
            int maxLength = firstPath.Length;
            int commonLength = 0;
            while (commonLength < maxLength)
            {
                char current = firstPath[commonLength];
                bool matched = true;
                for (int i = 1; i < paths.Length; i++)
                {
                    string candidate = paths[i];
                    if (candidate.Length <= commonLength || candidate[commonLength] != current)
                    {
                        matched = false;
                        break;
                    }
                }

                if (!matched)
                {
                    break;
                }

                commonLength++;
            }

            return commonLength == 0 ? string.Empty : firstPath.Substring(0, commonLength);
        }

        /// <summary>
        /// 获取规范的路径。
        /// </summary>
        /// <param name="path">要规范的路径。</param>
        /// <returns>规范的路径。</returns>
        /// <example>D:\Usr\Framework\ -> D:/Usr/Framework/</example>
        private static string GetRegularPath(string path)
        {
            if (path == null)
            {
                return null;
            }

            return path.Replace('\\', '/');
        }

        /// <summary>
        /// 标准 Windows 文件路径地址合并，返回结果示例：<c>Resources\JsonData\</c>。
        /// </summary>
        /// <param name="paths">路径params。</param>
        /// <returns>合并的路径。</returns>
        // ReSharper disable once InconsistentNaming
        public static string CombineUNCPath(params string[] paths)
        {
            var resultPath = System.IO.Path.Combine(paths);
            resultPath = FormatUNCPath(resultPath);
            return resultPath;
        }
        
        /// <summary>
        /// 格式化 UNC 地址。
        /// </summary>
        /// <param name="path">需要格式化的地址。</param>
        /// <returns>格式化后的 UNC 地址。</returns>
        /// <remarks>关于 UNC 的介绍：https://learn.microsoft.com/zh-cn/dotnet/standard/io/file-path-formats#unc-paths</remarks>
        /// <example>D:/Usr/Framework/ -> D:\Usr\Framework\</example>
        // ReSharper disable once InconsistentNaming
        private static string FormatUNCPath(string path)
        {
            // 与 GetRegularPath 对称：null 原样返回而非抛出（FormatToUnityPath(null) 已是 null 直通）
            if (path == null)
            {
                return null;
            }

            var fmtPath = path.Replace("/", "\\");
            return fmtPath;
        }
        
        /// <summary>
        /// 返回结果示例：github.com/Usr/Framework。
        /// </summary>
        /// <param name="paths">路径。</param>
        /// <returns>合并的路径。</returns>
        public static string CombineURL(params string[] paths)
        {
            var pathResult = System.IO.Path.Combine(paths);
            pathResult = GetRegularPath(pathResult);
            return pathResult;
        }
        
        public static bool IsLegalUri(string uri)
        {
            return !string.IsNullOrEmpty(uri) && uri.Contains("://");
        }
    
        public static bool IsLegalHttpUri(string uri)
        {
            return !string.IsNullOrEmpty(uri) && (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 判断是否是路径。
        /// </summary>
        /// <remarks>根目录下的文件可能不带 <c>/</c> 或 <c>\</c> 符号。</remarks>
        /// <param name="path">路径str。</param>
        /// <returns>是否是路径。</returns>
        public static bool IsPath(string path)
        {
            return path.Contains("\\") || path.Contains("/");
        }
    }
}
