using UnityEngine;

namespace Dsgarage.CsBench.Modern
{
    public static class ModernRegistration
    {
        [UnityEngine.Scripting.Preserve]
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            CsRegistry.Register(new S1ParamsModern());
            CsRegistry.Register(new S4SplitModern());
            CsRegistry.Register(new S6TempListModern());
            CsRegistry.Register(new S7ClosureModern());
            CsRegistry.Register(new S8LockModern());
        }
    }
}
