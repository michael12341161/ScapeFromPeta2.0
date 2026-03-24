using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ingamebgmusic : MonoBehaviour
{
    [Header("In-Game Background Music")]
    [SerializeField] private AudioSource audioSource;

    [Tooltip("Music clip to play when the scene starts")]
    [SerializeField] private AudioClip startMusic;

    [SerializeField, Range(0f, 1f)] private float volume = 1f;
    [SerializeField] private bool loop = true;
    [SerializeField] private bool playOnStart = true;

    // Start is called before the first frame update
    void Start()
    {
        if (playOnStart)
        {
            PlayGameStartMusic();
        }
    }

    /// <summary>
    /// Call this to start (or restart) the in-game background music.
    /// </summary>
    public void PlayGameStartMusic()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        if (audioSource == null)
        {
            Debug.LogWarning("ingamebgmusic: No AudioSource found. Add an AudioSource component or assign one in the Inspector.");
            return;
        }

        if (startMusic == null)
        {
            Debug.LogWarning("ingamebgmusic: No startMusic clip assigned.");
            return;
        }

        audioSource.clip = startMusic;
        audioSource.volume = volume;
        audioSource.loop = loop;
        audioSource.Play();
    }

    // Update is called once per frame
    void Update()
    {

    }
}
