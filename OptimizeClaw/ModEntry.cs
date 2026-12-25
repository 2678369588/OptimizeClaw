using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using NeoModLoader.api;

[assembly: IgnoresAccessChecksTo("Assembly-CSharp")]

namespace OptimizeClaw
{
    public class ModEntry : BasicMod<ModEntry>
    {
        protected override void OnModLoad()
        {
            try
            {
                OptimizeHost.Bootstrap();
                Debug.Log("[OptimizeClaw] OptimizeClaw 性能钳 v1.2.0 已装载 / loaded");
            }
            catch (Exception ex)
            {
                Debug.LogError("[OptimizeClaw] 装载异常：" + ex);
            }
        }
    }
}
