using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Reflection;

namespace QingHeCareHome.Core
{
    public static class ContractJsonMapper
    {
        private static readonly ConcurrentDictionary<Type, FieldInfo[]> Fields = new ConcurrentDictionary<Type, FieldInfo[]>();

        public static T Read<T>(string text) => ConvertValue<T>(SimpleJson.Parse(text));
        public static T ConvertValue<T>(object value) => (T)ConvertNode(typeof(T), value);
        public static string Write(object dto) => SimpleJson.Serialize(ToNode(dto));

        private static FieldInfo[] Shape(Type type) =>
            Fields.GetOrAdd(type, t => t.GetFields(BindingFlags.Instance | BindingFlags.Public));

        private static object ConvertNode(Type type, object value)
        {
            var target = Nullable.GetUnderlyingType(type) ?? type;
            if (value == null)
            {
                if (type.IsValueType && type == target) throw new FormatException("Unexpected null for " + type.Name);
                return null;
            }
            if (target.IsInstanceOfType(value)) return value;
            if (target.IsEnum)
            {
                if (value is string name && Enum.TryParse(target, name, true, out object parsed)) return parsed;
                if (value is long || value is int)
                {
                    try { return Enum.ToObject(target, Convert.ChangeType(value, Enum.GetUnderlyingType(target))); }
                    catch (OverflowException ex) { throw new FormatException("Enum value out of range for " + target.Name, ex); }
                }
                throw new FormatException("Invalid enum value for " + target.Name);
            }
            if (target == typeof(double) && value is long n) return (double)n;
            if (target == typeof(int) && value is long i && i >= int.MinValue && i <= int.MaxValue) return (int)i;
            if (target == typeof(int) && value is double d && d == Math.Truncate(d) && d >= int.MinValue && d <= int.MaxValue) return (int)d;
            if (target.IsArray && value is List<object> array)
            {
                var element = target.GetElementType();
                var result = Array.CreateInstance(element, array.Count);
                for (int j = 0; j < array.Count; j++) result.SetValue(ConvertNode(element, array[j]), j);
                return result;
            }
            if (value is Dictionary<string, object> map)
            {
                if (target.IsGenericType && target.GetGenericTypeDefinition() == typeof(Dictionary<,>) &&
                    target.GetGenericArguments()[0] == typeof(string))
                {
                    var dictionary = (IDictionary)Activator.CreateInstance(target);
                    var valueType = target.GetGenericArguments()[1];
                    foreach (var pair in map) dictionary.Add(pair.Key, ConvertNode(valueType, pair.Value));
                    return dictionary;
                }
                if (target.Namespace == typeof(TraceMetadataDto).Namespace && target.IsClass)
                {
                    var instance = Activator.CreateInstance(target);
                    foreach (var field in Shape(target))
                        if (map.TryGetValue(field.Name, out var item)) field.SetValue(instance, ConvertNode(field.FieldType, item));
                    return instance;
                }
            }
            throw new FormatException("Invalid JSON value for " + target.Name);
        }

        private static object ToNode(object value)
        {
            if (value == null || value is string || value.GetType().IsPrimitive || value is decimal) return value;
            if (value is Enum enumeration) return enumeration.ToString();
            if (value is IDictionary map)
            {
                var result = new Dictionary<string, object>();
                foreach (DictionaryEntry item in map) result.Add((string)item.Key, ToNode(item.Value));
                return result;
            }
            if (value is IEnumerable sequence)
            {
                var result = new List<object>();
                foreach (var item in sequence) result.Add(ToNode(item));
                return result;
            }
            var resultMap = new Dictionary<string, object>();
            foreach (var field in Shape(value.GetType())) resultMap.Add(field.Name, ToNode(field.GetValue(value)));
            return resultMap;
        }
    }
}
