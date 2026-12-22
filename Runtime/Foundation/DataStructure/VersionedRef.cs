using System;

namespace Moirai.Atropos
{
    /// <summary>版本校验来源：供 <see cref="VersionedRef{T}"/> 判断目标对象是否仍存活。</summary>
    public interface IObjectVersionSource
    {
        /// <summary>指定实例标识与版本是否仍存活。</summary>
        bool IsAlive(long id, int version);
    }

    /// <summary>
    /// 版本化引用：读取时校验目标版本，失效立即清空内部引用，防止池化对象 ABA 与跨会话残留。
    /// </summary>
    /// <typeparam name="T">引用对象类型。</typeparam>
    public struct VersionedRef<T> where T : class
    {
        private IObjectVersionSource _source;
        private long _id;
        private int _version;
        private T _target;

        internal VersionedRef(IObjectVersionSource source, long id, int version, T target)
        {
            _source = source;
            _id = id;
            _version = version;
            _target = target;
        }

        /// <summary>空引用。</summary>
        public static VersionedRef<T> None => default;

        internal long Id => _id;
        internal int Version => _version;

        /// <summary>当前是否仍指向存活对象；失效时清空内部引用。</summary>
        public bool IsAlive
        {
            get
            {
                if (_target == null) return false;
                if (_source != null && !_source.IsAlive(_id, _version))
                {
                    Clear();
                    return false;
                }
                return true;
            }
        }

        /// <summary>尝试取得目标对象；版本失效时清空内部引用并返回 false。</summary>
        public bool TryGet(out T value)
        {
            if (_target == null)
            {
                value = null;
                return false;
            }

            if (_source != null && !_source.IsAlive(_id, _version))
            {
                Clear();
                value = null;
                return false;
            }

            value = _target;
            return true;
        }

        /// <summary>立即清空内部引用与版本信息；只影响当前副本。</summary>
        public void Clear()
        {
            _source = null;
            _id = 0;
            _version = 0;
            _target = null;
        }
    }
}
