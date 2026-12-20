using System;

namespace QingHeCareHome.Core
{
    public sealed class SimulationClock
    {
        public int day { get; private set; } = 1;
        public int minuteOfDay { get; private set; }
        public string clockStr { get; private set; } = "00:00";
        public string shift { get; private set; } = Shift.Night;
        public int tick { get; private set; }
        public bool isPlaying { get; private set; }
        public float speedMultiplier { get; private set; } = 1f;

        public static int ToTick(int day, int minute)
        {
            if (day < 1 || minute < 0 || minute >= 1440) throw new ArgumentOutOfRangeException();
            return checked((day - 1) * 1440 + minute);
        }

        public static void FromTick(int tick, out int day, out int minute)
        {
            if (tick < 0) throw new ArgumentOutOfRangeException(nameof(tick));
            day = tick / 1440 + 1;
            minute = tick % 1440;
        }

        public static string Format(int minute) => (minute / 60).ToString("00") + ":" + (minute % 60).ToString("00");
        public static string ShiftAt(int minute) => minute < 420 || minute >= 1380 ? Shift.Night : minute < 900 ? Shift.Day : Shift.Evening;

        public void Sync(SimulationFrameDto frame, bool playing, float speed)
        {
            isPlaying = playing;
            speedMultiplier = speed;
            if (frame == null) return;
            tick = frame.tick;
            day = frame.day;
            minuteOfDay = frame.minute_of_day;
            clockStr = frame.clock_str;
            shift = frame.shift;
        }
    }
}
