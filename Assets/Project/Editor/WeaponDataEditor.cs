using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WeaponData))]
public sealed class WeaponDataEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        WeaponData data = (WeaponData)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Live firing preview", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Interval", $"{data.FireInterval:0.000} s");
        EditorGUILayout.LabelField("Rate", $"{60f / data.FireInterval:0} rounds/min");
        EditorGUILayout.LabelField("Burst duration",
            $"{Mathf.Max(1, data.burstCount) * data.FireInterval:0.000} s");
        EditorGUILayout.LabelField("Weapon mass", $"{data.weaponWeightKg:0.00} kg");
        EditorGUILayout.LabelField("One hand recoil factor",
            $"{data.oneHandedRecoilMultiplier / Mathf.Sqrt(Mathf.Max(0.1f, data.weaponWeightKg)):0.00}x");
        EditorGUILayout.LabelField("Two hand recoil factor",
            $"{data.twoHandedRecoilMultiplier / Mathf.Sqrt(Mathf.Max(0.1f, data.weaponWeightKg)):0.00}x");
    }
}
