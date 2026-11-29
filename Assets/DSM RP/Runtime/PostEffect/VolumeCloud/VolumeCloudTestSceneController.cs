using UnityEngine;

namespace DSM
{
    [DisallowMultipleComponent]
    public sealed class VolumeCloudTestSceneController : MonoBehaviour
    {
        [SerializeField] private VolumeCloudSetting m_VolumeCloudSetting;

        private bool m_Applied;
        private bool m_PreviousEnable;

        private void OnEnable()
        {
            if (!Application.isPlaying || m_VolumeCloudSetting == null)
            {
                return;
            }

            m_PreviousEnable = m_VolumeCloudSetting.m_Enable;
            m_VolumeCloudSetting.m_Enable = true;
            m_Applied = true;
        }

        private void OnDisable()
        {
            if (!m_Applied || m_VolumeCloudSetting == null)
            {
                return;
            }

            m_VolumeCloudSetting.m_Enable = m_PreviousEnable;
            m_Applied = false;
        }
    }
}
