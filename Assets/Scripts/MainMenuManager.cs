using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuManager : MonoBehaviour
{
    public void PlayGame()
    {
        Debug.Log("Start button clicked!");
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex + 1);
    }

    public void QuitGame()
    {
        Application.Quit();
        #if UNITY_EDITOR
        Debug.Log("Game Quit (only works in a built game.");
        #endif
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
