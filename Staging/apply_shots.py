"""After the phase-2 build: adds HumanAnimator.PoseNow (for the check pictures) and the BatchShots editor tool."""
import shutil

def edit(p, a, b):
    s = open(p, encoding='utf-8').read()
    assert a in s, (p, a[:80])
    open(p, 'w', encoding='utf-8').write(s.replace(a, b, 1))

P = 'Assets/_Game/Scripts/Passengers/HumanBuilder.cs'
edit(P, '''    void LateUpdate()
    {
        if (b == null) return;''', '''    /// <summary>Pose at once without waiting for frames (editor pictures): walking 0..1, sitting or not.</summary>
    public void PoseNow(float walking, bool sitting)
    {
        speed = walking * 1.2f; sit = sitting ? 1f : 0f; climb = 0f;
        LateUpdate();
    }

    void LateUpdate()
    {
        if (b == null) return;''')
shutil.copyfile('Staging/Editor/BatchShots.cs', 'Assets/_Game/Editor/BatchShots.cs')
print('shots tool applied')

edit('Assets/_Game/Editor/BusChecks.cs',
     'Check(SaveSystem.Data != null && SaveSystem.Data.money == 0 && SaveSystem.IsUnlocked("lalpari"), "a damaged save falls back to a fresh start");',
     'Check(SaveSystem.Data != null && SaveSystem.Data.money == BusCatalog.StartingMoney && SaveSystem.IsUnlocked("lalpari"), "a damaged save falls back to a fresh start (with the starting money)");')
print('save check updated')
