namespace Wuxia.EditorTools
{
    /// <summary>
    /// v1129 T talent checks (batch): the v1126e description audit, then the v1129 behaviour checks.
    /// m2_unity.ps1 -Mode setup -Project C:\Dev\wuxia-v1129 -Method Wuxia.EditorTools.TalentAuditV1129T.Run
    /// </summary>
    public static class TalentAuditV1129T
    {
        public static void Run()
        {
            Wuxia.TalentAuditV1126eCore.RunAll();
            Wuxia.TalentAuditV1129TCore.RunAll();
        }
    }
}
