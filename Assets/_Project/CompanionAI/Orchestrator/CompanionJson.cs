using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Xml;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Xiaosu.Tests.EditMode")]

namespace Xiaosu.CompanionAI.Orchestrator
{
    // The BCL JSON reader handles escaped strings, surrogate pairs and nested objects on Unity/Mono.
    // Only concrete data contracts are serialized. No runtime type names or general object graphs.
    internal static class CompanionJson
    {
        internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        private static DataContractJsonSerializer Codec<T>() => new DataContractJsonSerializer(typeof(T),
            new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });

        internal static T Decode<T>(string json) where T : class
        {
            try
            {
                byte[] bytes = Utf8.GetBytes(json);
                var quotas = new XmlDictionaryReaderQuotas { MaxDepth = 64, MaxStringContentLength = int.MaxValue,
                    MaxArrayLength = int.MaxValue, MaxNameTableCharCount = 1024 * 1024 };
                using var reader = JsonReaderWriterFactory.CreateJsonReader(bytes, quotas);
                var value = Codec<T>().ReadObject(reader) as T;
                if (value == null || reader.MoveToContent() != XmlNodeType.None) throw Invalid();
                if (value is VersionedDocument document && document.SchemaVersion != 1) throw Invalid();
                return value;
            }
            catch (Exception ex) when (ex is SerializationException || ex is XmlException || ex is ArgumentException || ex is OverflowException)
            {
                throw Invalid(); // Serializer diagnostics can contain fragments of a private document.
            }
        }

        internal static string Encode<T>(T value)
        {
            using var buffer = new MemoryStream();
            Codec<T>().WriteObject(buffer, value);
            return Utf8.GetString(buffer.ToArray());
        }

        internal static string ReadFile(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var bytes = new MemoryStream();
            var buffer = new byte[16384];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                bytes.Write(buffer, 0, read);
            }
            token.ThrowIfCancellationRequested();
            string text;
            try { text = Utf8.GetString(bytes.GetBuffer(), 0, checked((int)bytes.Length)); }
            catch (DecoderFallbackException) { throw Invalid(); }
            return text.Length > 0 && text[0] == '\ufeff' ? text.Substring(1) : text;
        }

        internal static FormatException Invalid() => new FormatException("本地 JSON 格式或版本无效。");
    }

    [DataContract]
    internal class VersionedDocument
    {
        [DataMember(Name = "schemaVersion", IsRequired = true)] public int SchemaVersion = 1;
    }

    [DataContract]
    internal sealed class DataFile<T> : VersionedDocument
    {
        [DataMember(Name = "data", IsRequired = true)] public T Data;
    }
}
