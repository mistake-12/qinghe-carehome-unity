namespace QingHeCareHome.Core
{
    public static class DreamJsonMapper
    {
        public static CohortManifestDto ReadCohortManifest(string text) => ContractJsonMapper.Read<CohortManifestDto>(text);
        public static DailyLogDto ReadDailyLog(string text) => ContractJsonMapper.Read<DailyLogDto>(text);
        public static DreamConsolidationDto ReadDreamConsolidation(string text) => ContractJsonMapper.Read<DreamConsolidationDto>(text);
        public static InterviewRecordDto ReadInterviewRecord(string text) => ContractJsonMapper.Read<InterviewRecordDto>(text);
        public static CowComparisonReportDto ReadCowComparisonReport(string text) => ContractJsonMapper.Read<CowComparisonReportDto>(text);
        public static AgentDreamBundleDto ReadAgentDreamBundle(string text) => ContractJsonMapper.Read<AgentDreamBundleDto>(text);
        public static string Write(object dto) => ContractJsonMapper.Write(dto);
    }
}
