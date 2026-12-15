using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Cache;
using System.Text;
using System.Threading;
using System.Xml;

namespace Dayfold
{
    internal static class ScheduleTransfer
    {
        internal const int MaxBytes = 2 * 1024 * 1024;

        static void CheckAddressText(string value)
        {
            if (value.Length > 8192 || value.IndexOf('\\') >= 0 || value.Any(Char.IsControl))
                throw new InvalidDataException(UiLang.Pick("订阅链接过长或含有无效字符，请重新复制完整链接。", "The subscription URL is too long or contains invalid characters. Copy the full URL again."));
        }

        internal static Uri Address(string value)
        {
            value = (value ?? "").Trim();
            CheckAddressText(value);
            if (value.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
                value = "https://" + value.Substring(9);
            Uri uri;
            if (!value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || !Uri.TryCreate(value, UriKind.Absolute, out uri) ||
                uri.Scheme != Uri.UriSchemeHttps || String.IsNullOrEmpty(uri.Host) || uri.UserInfo.Length > 0)
                throw new InvalidDataException(UiLang.Pick("请输入完整的 HTTPS 或 webcal 日历订阅链接。", "Enter a complete HTTPS or webcal subscription URL."));
            if (uri.Fragment.Length != 0) uri = new UriBuilder(uri) { Fragment = "" }.Uri;
            if (uri.AbsoluteUri.Length > 8192) throw new InvalidDataException(UiLang.Pick("日历订阅链接过长。", "The calendar subscription URL is too long."));
            return uri;
        }

        static Uri RedirectAddress(Uri current, string location)
        {
            Uri next;
            CheckAddressText(location ?? "");
            if (String.IsNullOrWhiteSpace(location) || !Uri.TryCreate(current, location, out next) || next.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException(UiLang.Pick("订阅服务返回了无效的 HTTPS 跳转。", "The server returned an invalid HTTPS redirect."));
            return Address(next.AbsoluteUri);
        }

        static HttpWebRequest SubscriptionRequest(Uri uri)
        {
            // A new anonymous request per hop keeps the previous feed URL and its headers private.
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.Method = "GET";
            request.AllowAutoRedirect = false;
            request.UseDefaultCredentials = false;
            request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            request.Headers[HttpRequestHeader.CacheControl] = "no-cache, no-store";
            request.Accept = "text/calendar, application/octet-stream;q=0.8, */*;q=0.2";
            request.Timeout = request.ReadWriteTimeout = 30000;
            request.AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip;
            return request;
        }

        internal static string FromFile(string path, CancellationToken token)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                if (String.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase))
                    return CalendarZip.Read(stream, token);
                if (stream.Length > MaxBytes) throw TooLarge();
                return ReadContent(stream, token);
            }
        }

        internal static string FromUrl(Uri initial, CancellationToken token)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                Uri uri = initial;
                var visited = new HashSet<string>(StringComparer.Ordinal);
                try {
                    for (int i = 0; i <= 5 && visited.Add(uri.AbsoluteUri); i++) {
                        timeout.Token.ThrowIfCancellationRequested();
                        var request = SubscriptionRequest(uri);
                        using (timeout.Token.Register(request.Abort))
                        using (var response = (HttpWebResponse)request.GetResponse()) {
                            int status = (int)response.StatusCode;
                            if (status == 301 || status == 302 || status == 303 || status == 307 || status == 308) {
                                uri = RedirectAddress(uri, response.Headers[HttpResponseHeader.Location]);
                                continue;
                            }
                            if (status != 200) throw new InvalidDataException(UiLang.Pick("订阅服务未返回日历数据。", "The server did not return calendar data."));
                            if (response.ContentLength > MaxBytes) throw TooLarge();
                            using (var stream = response.GetResponseStream()) return ReadContent(stream, timeout.Token);
                        }
                    }
                    throw new InvalidDataException(UiLang.Pick("订阅链接的跳转次数过多。", "The subscription URL redirected too many times."));
                }
                catch (WebException e) {
                    if (e.Response != null) e.Response.Close();
                    token.ThrowIfCancellationRequested();
                    throw new InvalidDataException(timeout.IsCancellationRequested ? UiLang.Pick("订阅请求超时，请稍后重试。", "The subscription request timed out. Try again later.") : UiLang.Pick("无法读取订阅，请检查网络以及链接是否仍然有效。", "Could not load this subscription. Check your connection and the subscription URL."));
                }
                catch (OperationCanceledException) {
                    token.ThrowIfCancellationRequested();
                    throw new InvalidDataException(UiLang.Pick("订阅请求超时，请稍后重试。", "The subscription request timed out. Try again later."));
                }
            }
        }

        static InvalidDataException TooLarge() { return new InvalidDataException(UiLang.Pick("单个日历最多可导入 2 MiB。", "Each calendar can be up to 2 MiB.")); }

        static string ReadContent(Stream stream, CancellationToken token)
        {
            using (var buffer = new MemoryStream()) {
                var chunk = new byte[8192];
                int count;
                while ((count = stream.Read(chunk, 0, chunk.Length)) > 0) {
                    token.ThrowIfCancellationRequested();
                    if (count > MaxBytes - buffer.Length) throw TooLarge();
                    buffer.Write(chunk, 0, count);
                }
                return DecodeCalendar(buffer.GetBuffer(), (int)buffer.Length);
            }
        }

        internal static string DecodeCalendar(byte[] bytes, int length)
        {
            string content;
            try { content = new UTF8Encoding(false, true).GetString(bytes, 0, length).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException) { throw new InvalidDataException(UiLang.Pick("请使用 UTF-8 编码的 iCalendar 文件。", "Choose an iCalendar file encoded in UTF-8.")); }
            try { XmlConvert.VerifyXmlChars(content); }
            catch (XmlException) { throw new InvalidDataException(UiLang.Pick("日历中含有无法保存的控制字符。", "The calendar contains control characters that cannot be saved.")); }
            CalendarEngine.Validate(content);
            return content;
        }
    }
}
