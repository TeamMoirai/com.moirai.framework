using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace Moirai.Atropos
{
    /// <summary>
    /// 自定义的 JSON 契约解析器：排除框架不支持序列化的类型，落实 <see cref="JsonPropertyAttribute"/> 的重命名与读写开关。
    /// </summary>
    /// <remarks>
    /// 消费方有两处： <see cref="NewtonsoftJsonHandler"/>（Json 后端本体）与框架 <c>EventDebuggerEventRecord</c> 的事件记录导出。 <br />
    /// 原先住框架 <c>Runtime/Core/Events</c>，框架 2.0.0 移除 Events 系统时被一并清掉，本插件是唯一使用方，落回插件内。
    /// </remarks>
    public class CustomContractResolver : DefaultContractResolver
    {
        /// <inheritdoc />
        protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization memberSerialization)
        {
            JsonProperty property = base.CreateProperty(member, memberSerialization);

            // 检查属性类型是否属于不支持序列化的命名空间
            if (JsonTypeSupport.IsNotDataType(property.PropertyType))
            {
                property.Ignored = true;
            }
            else if (member.GetCustomAttribute(typeof(JsonPropertyAttribute)) is JsonPropertyAttribute attr)
            {
                property.Writable = attr.Serializable;
                property.Readable = attr.Deserializable;

                property.PropertyName = attr.SerializeName ?? property.PropertyName;
            }

            return property;
        }
    }
}
