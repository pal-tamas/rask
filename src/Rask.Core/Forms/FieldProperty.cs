using System.Globalization;
using System.Reflection;

namespace Rask.Core.Forms;

// A component's field (`decimal Amount;`) seen as the property a binding reads and writes, so every control, rule and
// placement that takes a PropertyInfo takes a plain form's field as it is: its value, type, name and attributes.
internal sealed class FieldProperty(FieldInfo field) : PropertyInfo
{
    internal FieldInfo Field { get; } = field;

    public override string Name => Field.Name;

    public override Type PropertyType => Field.FieldType;

    public override Type? DeclaringType => Field.DeclaringType;

    public override Type? ReflectedType => Field.ReflectedType;

    public override PropertyAttributes Attributes => PropertyAttributes.None;

    public override bool CanRead => true;

    public override bool CanWrite => !Field.IsInitOnly;

    public override Module Module => Field.Module;

    public override int MetadataToken => Field.MetadataToken;

    public override object? GetValue(object? obj, BindingFlags invokeAttr, Binder? binder, object?[]? index, CultureInfo? culture) =>
        Field.GetValue(obj);

    public override void SetValue(object? obj, object? value, BindingFlags invokeAttr, Binder? binder, object?[]? index, CultureInfo? culture)
    {
        Field.SetValue(obj, value);
        if (obj is not null)
        {
            ComponentMembers.Wrote(obj, this);
        }
    }

    public override MethodInfo[] GetAccessors(bool nonPublic) => [];

    public override MethodInfo? GetGetMethod(bool nonPublic) => null;

    public override MethodInfo? GetSetMethod(bool nonPublic) => null;

    public override ParameterInfo[] GetIndexParameters() => [];

    public override object[] GetCustomAttributes(bool inherit) => Field.GetCustomAttributes(inherit);

    public override object[] GetCustomAttributes(Type attributeType, bool inherit) => Field.GetCustomAttributes(attributeType, inherit);

    public override IList<CustomAttributeData> GetCustomAttributesData() => Field.GetCustomAttributesData();

    public override bool IsDefined(Type attributeType, bool inherit) => Field.IsDefined(attributeType, inherit);

    public override bool Equals(object? obj) => obj is FieldProperty other && other.Field.Equals(Field);

    public override int GetHashCode() => Field.GetHashCode();
}
