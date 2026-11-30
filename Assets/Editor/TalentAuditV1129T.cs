namespace Wuxia.EditorTools
{
    /// <summary>
    /// v1129 T talent checks (batch): v1129 talent behaviour checks.
    /// m2_unity.ps1 -Mode setup -Project C:\Dev\wuxia-v1129 -Method Wuxia.EditorTools.TalentAuditV1129T.Run
    /// </summary>
    public static class TalentAuditV1129T
    {
        public static void Run()
        {
            int failures = Wuxia.TalentAuditV1129TCore.RunAll();
            if (failures > 0) throw new System.InvalidOperationException($"天賦行為檢查失敗 {failures} 項");
        }
    }
}
