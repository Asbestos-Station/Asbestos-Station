# health analyzer
asbestos-analyzer-pain-mild = • [color=yellow]Mild pain[/color] in the {$part}:
asbestos-analyzer-pain-moderate = • [color=orange]Moderate pain[/color] in the {$part}:
asbestos-analyzer-pain-severe = • [color=red]Severe pain[/color] in the {$part}:

asbestos-analyzer-pain-cause-Unknown = unknown cause
asbestos-analyzer-pain-cause-Wound = wounds
asbestos-analyzer-pain-cause-HeldOpenWound = wound that can't close without surgery
asbestos-analyzer-pain-cause-Fracture = damaged bone, needs surgery (Mend Bones)
asbestos-analyzer-pain-cause-MendedBone = mended bone, goes away over time
asbestos-analyzer-pain-cause-Surgery = recent surgery, goes away over time
asbestos-analyzer-pain-cause-Infection = infection

asbestos-analyzer-open-incision = • [color=red]Open surgical incision[/color] in the {$part}:
asbestos-analyzer-open-incision-hint = bleeds when standing up, needs surgery (Close Incision)

asbestos-analyzer-painkillers = • [color=lightblue]Painkillers active[/color] ({$time} left):
asbestos-analyzer-painkillers-hint = no effect on bone pain
asbestos-analyzer-painkillers-strong = • [color=lightblue]Strong painkillers active[/color] ({$time} left)

# patient
asbestos-open-incision-bleeding = Your open surgical incision is bleeding!

# guidebook
asbestos-effect-guidebook-suppress-pain-strong =
    { $chance ->
        [1] Suppresses
       *[other] suppress
    } the patient's pain, even from fractures and surgery
