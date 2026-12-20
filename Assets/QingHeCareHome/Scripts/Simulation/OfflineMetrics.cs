using System;
using System.Linq;
using QingHeCareHome.Core;

namespace QingHeCareHome.Simulation
{
    internal sealed class OfflineMetrics
    {
        public double Distance, Wait, Communication, Care, TaskOnly;
        public int Bells, BellsToday, Answers, Visits, Refusals, BusyBells;
        private double[] finished = new double[5];
        private int shiftCount;
        private double maxError, staffMinutes;

        internal OfflineMetrics Copy()
        {
            var copy = (OfflineMetrics)MemberwiseClone();
            copy.finished = (double[])finished.Clone();
            return copy;
        }

        internal void CloseShift(OfflineStaff[] roster)
        {
            foreach (var staff in roster)
            {
                double error = Check(staff.Buckets, 480);
                maxError = Math.Max(maxError, error);
                for (int i = 0; i < finished.Length; i++) finished[i] += staff.Buckets[i];
                shiftCount++;
                staffMinutes += 480;
            }
        }

        private static double Check(double[] b, double elapsed)
        {
            double error = Math.Abs(b[0] + b[1] + b[2] + b[3] - elapsed);
            if (error >= 1e-9 || b[4] > b[1] + 1e-9) throw new InvalidOperationException("Shift accounting invariant violated.");
            return error;
        }

        public ConservationCountersDto Conservation(OfflineStaff[] roster, int elapsed)
        {
            var current = new double[5];
            foreach (var staff in roster)
            {
                Check(staff.Buckets, elapsed);
                for (int i = 0; i < current.Length; i++) current[i] += staff.Buckets[i] / roster.Length;
            }
            return new ConservationCountersDto
            {
                shift_elapsed_min = elapsed, shift_target_min = 480, walk_min = current[0], care_min = current[1],
                dedicated_comm_min = current[2], idle_min = current[3], concurrent_comm_min = current[4],
                conservation_error_min = Check(current, elapsed), completed_shift_avg = shiftCount == 0 ? null : new CompletedShiftAvgDto
                {
                    shift_target_min = 480, shift_count = shiftCount, walk_min = finished[0] / shiftCount, care_min = finished[1] / shiftCount,
                    dedicated_comm_min = finished[2] / shiftCount, idle_min = finished[3] / shiftCount, concurrent_comm_min = finished[4] / shiftCount,
                    max_conservation_error_min = maxError
                }
            };
        }

        public KpiSummaryDto Summary(OfflineStaff[] roster, OfflineResident[] residents, int tick, int elapsed, BaselineReferenceKpisDto reference)
        {
            double days = (tick + 60.0) / 1440;
            double minutes = staffMinutes + elapsed * roster.Length;
            var stats = new KpiSummaryDto
            {
                deadheading_distance_m_per_shift = Distance * 480 / Math.Max(1, minutes), random_call_bells_today = BellsToday,
                random_call_bells_per_day = Bells / days, effective_comm_min_per_resident_day = Communication / residents.Length / days,
                mean_loneliness = residents.Average(r => r.Loneliness), caregiver_burnout_index = roster.Average(s => s.Burnout),
                silence_burnout_index = roster.Average(s => s.Silence), rtc_incidence_rate = (double)Refusals / Math.Max(1, Visits),
                mean_call_bell_wait_min = Wait / Math.Max(1, Answers), default_comm_rate = TaskOnly / Math.Max(1, Care),
                call_bell_interruption_rate = (double)BusyBells / Math.Max(1, Bells),
                passive_idle_rate = (finished[3] + roster.Sum(s => s.Buckets[3])) / Math.Max(1, minutes)
            };
            if (reference == null) return stats;
            stats.deltas_vs_baseline = new KpiDeltasDto
            {
                deadheading_pct = Percent(stats.deadheading_distance_m_per_shift, reference.deadheading_distance_m_per_shift),
                call_bells_pct = Percent(stats.random_call_bells_per_day, reference.random_call_bells_per_day),
                effective_comm_pct = Percent(stats.effective_comm_min_per_resident_day, reference.effective_comm_min_per_resident_day),
                loneliness_delta = stats.mean_loneliness - reference.mean_loneliness, burnout_delta = stats.caregiver_burnout_index - reference.caregiver_burnout_index,
                rtc_delta_pct = Percent(stats.rtc_incidence_rate, reference.rtc_incidence_rate)
            };
            return stats;
        }

        private static double Percent(double value, double reference) => reference > 0 ? (value / reference - 1) * 100 : 0;
    }
}
