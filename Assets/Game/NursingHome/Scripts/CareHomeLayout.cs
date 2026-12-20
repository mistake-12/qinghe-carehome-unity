using UnityEngine;

namespace CareHome
{
    // A fixed landscape canvas is letterboxed even when the host window is portrait.
    public static class CareHomeLayout
    {
        public const float Width=1600, Height=900, Header=92;
        public static Rect Canvas(float width,float height)
        {
            float scale=Mathf.Min(Mathf.Max(1,width)/Width,Mathf.Max(1,height)/Height);
            return new Rect(Mathf.Max(0,(width-Width*scale)/2),Mathf.Max(0,(height-Height*scale)/2),Mathf.Min(width,Width*scale),Mathf.Min(height,Height*scale));
        }
        public static float DockHeight(bool open,bool expanded)=>open?(expanded?486:300):48;
        public static Rect MapViewport(float width,float height,bool open,bool expanded)
        {
            Rect canvas=Canvas(width,height);float scale=canvas.width/Width;
            float bottom=Height-DockHeight(open,expanded);
            return new Rect(canvas.x/width,1-(canvas.y+bottom*scale)/height,canvas.width/width,(bottom-Header)*scale/height);
        }
        public static Rect Column(int index,int count,float top,float height)
        {
            float width=(Width-32-(count-1)*16)/count;
            return new Rect(16+index*(width+16),top,width,height);
        }
    }
}
