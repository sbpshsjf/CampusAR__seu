#if UNITY_EDITOR
using System.Linq; using UnityEditor; using UnityEngine; using Vuforia; using SRTP.Tour.Dev;
namespace SRTP.Tour.Editor {
 public sealed class TourTargetSimulatorWindow:EditorWindow{
  float distance=.5f,width=.283f; int preset;
  [MenuItem("SRTP/识别模拟器")] [MenuItem("SRTP/TargetSimulator")] public static void Open()=>GetWindow<TourTargetSimulatorWindow>("识别模拟器");
  void OnGUI(){EditorGUILayout.HelpBox("仅 Play Mode 使用；不会进入安装包。",MessageType.Info); if(EditorApplication.isPlaying){ using(new EditorGUI.DisabledScope(false)){
   preset=EditorGUILayout.Popup("预设",preset,new[]{"屏幕测试","真实建筑"}); width=EditorGUILayout.FloatField("目标宽度 (m)",preset==1?20:width); distance=EditorGUILayout.FloatField("距离 (m)",preset==1?15:distance);
   if(preset==1){width=20;distance=15;} else if(GUILayout.Button("恢复屏幕测试")){width=.283f;distance=.5f;}
   foreach(var g in TourTargetSimulator.EnabledObservers().GroupBy(o=>o.TargetName)){EditorGUILayout.BeginHorizontal();EditorGUILayout.LabelField(g.Key);
    if(GUILayout.Button("TRACKED"))foreach(var o in g)TourTargetSimulator.SetStatus(o,Status.TRACKED,distance,width);
    if(GUILayout.Button("EXTENDED_TRACKED"))foreach(var o in g)TourTargetSimulator.SetStatus(o,Status.EXTENDED_TRACKED,distance,width);
    if(GUILayout.Button("NO_POSE"))foreach(var o in g)TourTargetSimulator.SetStatus(o,Status.NO_POSE,distance,width); EditorGUILayout.EndHorizontal();}
  }} else EditorGUILayout.LabelField("请先进入 Play Mode。"); Repaint();}
 }
}
#endif
