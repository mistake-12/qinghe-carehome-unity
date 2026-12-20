using System.Collections.Generic;
using System.Linq;
using QingHeCareHome.Core;

namespace QingHeCareHome.Simulation
{
    internal static class OfflineWardAnchors
    {
        internal static FurnitureAnchorDto Seat(RoomDefinitionDto room,int index,bool dining)
        {
            // Reserve authored sitting positions by ordinal. Both meal waves use the same tables.
            var seats=room.anchors.Where(a=>dining ? a.slot_id.StartsWith("dining_chair_") :
                (a.posture_type=="sit_sofa" || a.posture_type=="sit_chair") &&
                a.slot_id!="sofa_west_n" && a.slot_id!="sofa_east_n")
                .GroupBy(a=>(a.pos[0],a.pos[2])).Select(g=>g.First()).ToArray();
            return index<seats.Length ? seats[index] : null;
        }
        internal static FurnitureAnchorDto[] Build(RoomDefinitionDto room)
        {
            var result = new List<FurnitureAnchorDto>();
            void Add(string id, string asset, double x, double y, double z, double facing = 0, string glow = null)
            {
                result.Add(new FurnitureAnchorDto
                {
                    slot_id = id, asset_key = asset, pos = new[] { x, y, z }, facing_deg = facing, emissive_mesh = glow
                });
            }
            if (room.capacity > 0)
            {
                int s = room.center[1] > 0 ? 1 : -1;
                bool two = room.capacity == 2;
                void Local(string id, string asset, double x, double y, double z, double facing = 0, string glow = null) =>
                    Add(id, asset, room.center[0] + x, y, room.center[1] + s * z, (facing + (s > 0 ? 180 : 0)) % 360, glow);
                for (int slot = 0; slot < room.capacity; slot++)
                {
                    int side = slot == 0 ? -1 : 1;
                    Local("bed_" + slot, "furniture_nursing_bed", two ? side * 1.15 : -0.45, 0, 0.95);
                    Local("nightstand_" + slot, "furniture_nightstand", two ? side * 0.35 : 0.45, 0, two ? 1.55 : 1.45);
                    Local("memory_card_stand_" + slot, "prop_memory_card_stand", two ? side * 0.35 : 0.45, 0.62, two ? 1.55 : 1.45, 0, "MemoryCard_Glow_" + slot);
                    Local("call_bell_" + slot, "prop_call_bell", two ? side * 0.42 : 0.38, 0.62, two ? 1.42 : 1.32);
                    Local("caregiver_stand_" + slot, null, two ? side * 0.35 : 0.40, 0, two ? 0.40 : 0.35, slot == 0 ? 270 : 90);
                    Local("chair_" + slot, "furniture_armchair", two ? side * 1.25 : 0.85, 0, two ? -1.05 : -0.85, slot == 0 ? 45 : 315);
                }
                Local("wheelchair_park", "prop_wheelchair", two ? 0 : -0.85, 0, two ? -1.65 : -1.55, 180);
                Local("door_lamp", "prop_door_lamp", two ? 0.75 : 0.72, 1.25, -2.59, 0, "DoorLamp_Bulb");
                Local("room_plaque", "prop_room_plaque", two ? -0.75 : -0.72, 1.15, -2.59);
            }
            switch (room.room_id)
            {
                case "nurse_station":
                    Add("counter_center", "furniture_nurse_desk", 0, 0, -0.9);
                    Add("med_cart_bay", "prop_med_cart", -4.6, 0, -1.6);
                    Add("nursing_cart_bay", "prop_nursing_cart", 4.6, 0, -1.6);
                    Add("elevator_core", null, -5.5, 0, 2.2);
                    for (int i = 0; i < 7; i++) Add("cg_idle_" + i, null, -2.4 + 0.8 * i, 0, -1.8);
                    break;
                case "dining_room":
                    Add("T1", "furniture_dining_table", -4.4, 0, 5.2);
                    Add("T2", "furniture_dining_table", -1, 0, 5.2);
                    Add("T3", "furniture_dining_table", -4.4, 0, 9.2);
                    Add("T4", "furniture_dining_table", -1, 0, 9.2);
                    Add("T5", "furniture_dining_table", -2.7, 0, 7.2);
                    break;
                case "activity_room":
                    Add("tv_wall", "furniture_bookshelf_tv", 3.8, 0, 10.8);
                    Add("lounge_sofa", "furniture_lounge_sofa", 3.8, 0, 7.8);
                    Add("tea_table", null, 3.8, 0, 9.2);
                    Add("bookshelf", null, 5.8, 0, 5.6);
                    for (int i = 0; i < 8; i++) Add("activity_seat_" + i, null, 2.2 + i % 4, 0, 5.5 + i / 4);
                    break;
                case "assisted_bath":
                    Add("assisted_tub", "furniture_assisted_tub", 3.6, 0, -6.2);
                    Add("dressing_bench", null, 1.3, 0, -5.2);
                    Add("wheelchair_park", "prop_wheelchair", 1.5, 0, -3.8);
                    break;
                case "utility_room":
                    Add("med_cabinet", null, -5.4, 0, -6.8);
                    Add("linen_rack", null, -1.4, 0, -6.8);
                    Add("prep_counter", null, -3.2, 0, -5.5);
                    break;
            }
            return result.ToArray();
        }
    }
}
