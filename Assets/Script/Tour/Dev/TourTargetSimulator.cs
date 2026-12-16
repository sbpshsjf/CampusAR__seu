#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using Vuforia;
namespace SRTP.Tour.Dev {
 public static class TourTargetSimulator {
  static MethodInfo setter;
  public static IReadOnlyList<ObserverBehaviour> EnabledObservers()=>UnityEngine.Object.FindObjectsOfType<ObserverBehaviour>(true).Where(o=>o&&o.isActiveAndEnabled&&!string.IsNullOrEmpty(o.TargetName)).ToList();
  public static bool SetStatus(ObserverBehaviour o, Status s,float distance,float width){
   // 只在 Play Mode 下模拟：在 Edit Mode 里移动、缩放目标会改动场景文件。
   if(!Application.isPlaying)return false;
   if(!o||!o.isActiveAndEnabled)return false;
   setter=setter??typeof(ObserverBehaviour).GetMethod("SetTargetStatus",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
   if(setter==null)return false;
   if(s==Status.TRACKED&&Camera.main){
    var c=Camera.main.transform; o.transform.SetPositionAndRotation(c.position+c.forward*distance,Quaternion.LookRotation(c.up,-c.forward));
    var image=o as ImageTargetBehaviour; var sw=image!=null?image.GetSize().x:1f;
    if(sw>0&&width>0)o.transform.localScale=Vector3.one*(width/sw);
   }
   setter.Invoke(o,new object[]{new TargetStatus(s,s==Status.NO_POSE?StatusInfo.NOT_OBSERVED:StatusInfo.NORMAL)}); return true;
  }
  public static IEnumerable<ObserverBehaviour> ByTarget(string n)=>EnabledObservers().Where(o=>o.TargetName==n);
 }
}
#endif