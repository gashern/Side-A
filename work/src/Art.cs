using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace SideA {
// Drawn at the display's native resolution, including the record grooves.
class Artwork:FrameworkElement{
    readonly int variant;
    public Artwork(int v,double size){variant=v; Width=size;Height=v==-1?size*0.62:size;IsHitTestVisible=false;}
    static SolidColorBrush C(string color){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));b.Freeze();return b;}
    static void Circle(DrawingContext d,double x,double y,double radius,Brush b){d.DrawEllipse(b,null,new Point(x,y),radius,radius);}
    static void Bars(DrawingContext d,Brush b){
        int[] h={17,34,55,29,42,20};
        for(int i=0;i<6;i++)d.DrawRoundedRectangle(b,null,new Rect(17+i*11.5,50-h[i]/2.0,7.5,h[i]),3.75,3.75);
    }
    protected override void OnRender(DrawingContext d){
        base.OnRender(d);
        Brush ink=C("#232523"),cream=C("#FFF3DB"),red=C("#FE6138");
        d.PushTransform(new ScaleTransform(ActualWidth/100,ActualWidth/100));
        if(variant==-2){
            d.DrawRoundedRectangle(red,null,new Rect(0,0,100,100),25,25);Bars(d,ink);
        }else if(variant==-1){
            d.DrawEllipse(C("#180F0C06"),null,new Point(50,56),39,2.2);
            Circle(d,63,29,25,ink);
            for(int i=0;i<12;i++)d.DrawEllipse(null,new Pen(C(i%4==1?"#777873":"#494B47"),0.39),new Point(63,29),11+1.04*i,11+1.04*i);
            d.DrawGeometry(C("#2EFFFFFF"),null,Geometry.Parse("M63 29L77 9 A25 25 0 0 1 85 18Z M63 29 L49 49 A25 25 0 0 1 42 40Z"));
            Circle(d,63,29,9.6,red);Circle(d,63,29,6.6,cream);Circle(d,63,29,1.85,ink);
            d.PushTransform(new RotateTransform(-8,36,31));
            d.DrawRoundedRectangle(C("#16000000"),null,new Rect(12,8,50,50),1,1);
            d.DrawRoundedRectangle(red,null,new Rect(11,6,50,50),1,1);
            d.PushClip(new RectangleGeometry(new Rect(11,6,50,50)));
            for(int i=0;i<10;i++)d.DrawEllipse(null,new Pen(cream,1.75),new Point(13,54),7+i*3.45,7+i*3.45);
            d.DrawRectangle(ink,null,new Rect(45,10,12,5.5));
            for(int i=0;i<6;i++)d.DrawRectangle(cream,null,new Rect(46.8+i*1.47,11,0.36+(i%2)*0.4,3.4));
            d.Pop();d.Pop();
            d.DrawGeometry(ink,null,Geometry.Parse("M91 7Q91 13 96 13Q91 13 91 19Q91 13 86 13Q91 13 91 7 M5 34Q5 38 9 38Q5 38 5 42Q5 38 1 38Q5 38 5 34"));
        }else{
            string[] colors={"#FF7950","#A2B5FF","#B3CE98","#F3CA62","#ECAACB","#80C9BE","#FFC39B"};
            var k=variant%7; var color=C(colors[k]);
            d.PushClip(new RectangleGeometry(new Rect(0,0,100,100),16,16));d.DrawRectangle(color,null,new Rect(0,0,100,100));
            if(k%3==0){
                for(int i=0;i<6;i++)d.DrawEllipse(null,new Pen(ink,5),new Point(8,96),11+i*14,11+i*14);
                Circle(d,79,20,9,cream);
            }else if(k%3==1){
                d.PushTransform(new RotateTransform(-30,50,50));
                for(int i=-1;i<6;i++)d.DrawRoundedRectangle(ink,null,new Rect(i*20,15+9*(i%3),14,85),7,7);
                d.Pop();Circle(d,69,66,15,cream);
            }else{
                Circle(d,50,50,40,ink);Circle(d,50,50,19,cream);Circle(d,50,50,7,color);
                d.DrawRectangle(color,null,new Rect(0,46,100,8));
            }
            d.Pop();
        }
        d.Pop();
    }
}
}
