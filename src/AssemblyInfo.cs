using System.Reflection;
using System.Runtime.Versioning;

[assembly: AssemblyTitle("SuperSuspend")]
[assembly: AssemblyProduct("SuperSuspend")]
[assembly: AssemblyDescription("Заморозка процесів з трею")]
[assembly: AssemblyVersion("1.0.0.0")]
// csc сам цього атрибута не ставить, а без нього рантайм вмикає режим сумісності з 4.0
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
