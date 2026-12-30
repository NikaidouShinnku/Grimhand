using UnityEngine;

namespace Grimhand.Presentation.Localization
{
    /// <summary>挂在不该翻译的文本上（例如语言名称本身）。</summary>
    [DisallowMultipleComponent]
    public sealed class KeepOriginalText : MonoBehaviour
    {
    }
}
