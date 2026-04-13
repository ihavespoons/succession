using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace RimSuccession.Networking
{
    /// <summary>
    /// Minimal JSON helpers using DataContractJsonSerializer (ships with .NET Framework).
    /// We avoid Newtonsoft.Json to stay dependency-free.
    /// </summary>
    public static class Json
    {
        public static string Serialize<T>(T obj)
        {
            if (obj == null) return "null";
            using (var ms = new MemoryStream())
            {
                var serializer = new DataContractJsonSerializer(typeof(T));
                serializer.WriteObject(ms, obj);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public static T Deserialize<T>(string json)
        {
            if (string.IsNullOrEmpty(json)) return default(T);
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var serializer = new DataContractJsonSerializer(typeof(T));
                return (T)serializer.ReadObject(ms);
            }
        }
    }
}
