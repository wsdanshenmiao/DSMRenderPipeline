using UnityEngine;

namespace DSM
{
    [DisallowMultipleComponent]
    public sealed class SSRSceneController : MonoBehaviour
    {
        [SerializeField] private SSRPassSetting m_SSRSetting;

        private bool m_Applied;
        private bool m_PreviousEnable;

        private void OnEnable()
        {
            if (!Application.isPlaying || m_SSRSetting == null)
            {
                return;
            }

            m_PreviousEnable = m_SSRSetting.m_Enable;
            m_SSRSetting.m_Enable = true;
            m_Applied = true;
        }

        private void OnDisable()
        {
            if (!m_Applied || m_SSRSetting == null)
            {
                return;
            }

            m_SSRSetting.m_Enable = m_PreviousEnable;
            m_Applied = false;
        }
    }
}
