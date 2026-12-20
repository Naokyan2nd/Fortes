using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

/// <summary>
/// 攻撃 Trail プレハブの簡易オブジェクトプール（プレイヤー／敵共通）。
/// </summary>
public static class AttackTrailPool
{
    sealed class Tag : MonoBehaviour
    {
        public int PrefabId;
    }

    static readonly Dictionary<int, Stack<GameObject>> Pools = new();
    static Transform s_root;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Pools.Clear();
        s_root = null;
    }

    public static GameObject Rent(GameObject prefab, Vector3 worldPosition, Quaternion rotation)
    {
        if (prefab == null)
        {
            return null;
        }

        int key = prefab.GetInstanceID();
        if (Pools.TryGetValue(key, out Stack<GameObject> stack))
        {
            while (stack.Count > 0)
            {
                GameObject pooled = stack.Pop();
                if (pooled == null)
                {
                    continue;
                }

                Transform t = pooled.transform;
                t.DOKill(false);
                t.SetParent(null, false);
                t.SetPositionAndRotation(worldPosition, rotation);
                pooled.SetActive(true);
                RestartParticles(pooled);
                return pooled;
            }
        }

        GameObject instance = Object.Instantiate(prefab, worldPosition, rotation);
        Tag tag = instance.GetComponent<Tag>();
        if (tag == null)
        {
            tag = instance.AddComponent<Tag>();
        }

        tag.PrefabId = key;
        return instance;
    }

    public static void Return(GameObject instance)
    {
        if (instance == null)
        {
            return;
        }

        Tag tag = instance.GetComponent<Tag>();
        if (tag == null)
        {
            Object.Destroy(instance);
            return;
        }

        instance.transform.DOKill(false);
        StopParticles(instance);
        instance.SetActive(false);
        instance.transform.SetParent(EnsureRoot(), false);

        if (!Pools.TryGetValue(tag.PrefabId, out Stack<GameObject> stack))
        {
            stack = new Stack<GameObject>();
            Pools[tag.PrefabId] = stack;
        }

        stack.Push(instance);
    }

    static Transform EnsureRoot()
    {
        if (s_root != null)
        {
            return s_root;
        }

        var go = new GameObject("Runtime_AttackTrailPool");
        Object.DontDestroyOnLoad(go);
        s_root = go.transform;
        return s_root;
    }

    static void RestartParticles(GameObject instance)
    {
        ParticleSystem[] systems = instance.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem ps = systems[i];
            ps.Clear(true);
            ps.Play(true);
        }
    }

    static void StopParticles(GameObject instance)
    {
        ParticleSystem[] systems = instance.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            systems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
