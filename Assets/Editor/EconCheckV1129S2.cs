namespace Wuxia.EditorTools
{
    /// <summary>
    /// v1129 S2ECON checks + small 旬 simulation (batch):
    /// m2_unity.ps1 -Mode setup -Project C:\Dev\wuxia-v1129-s2econ -Method Wuxia.EditorTools.EconCheckV1129S2.Run
    /// Output: C:\Dev\wuxia-ops\v1129_s2econ_check.md
    /// </summary>
    public static class EconCheckV1129S2
    {
        public static void Run()
        {
            int failures = Wuxia.EconCheckV1129S2Core.RunAll();
            if (failures > 0) throw new System.InvalidOperationException($"S2ECON 檢查失敗 {failures} 項");
        }
    }
}
