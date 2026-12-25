using System;

namespace System.Runtime.CompilerServices
{
    // Unity Mono 支持该运行时特性；配合 Harmony FieldRefAccess，确保预编译 DLL 在非公开成员上无访问异常。
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public sealed class IgnoresAccessChecksToAttribute : Attribute
    {
        public string AssemblyName { get; private set; }
        public IgnoresAccessChecksToAttribute(string assemblyName) { AssemblyName = assemblyName; }
    }
}
