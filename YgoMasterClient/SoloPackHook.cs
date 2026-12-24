using System;
using IL2CPP;

namespace YgoMasterClient
{
    /// <summary>
    /// Opens the native 3D pack opening UI after SoloClear finishes when the server sets Solo.Result.open_pack.
    /// </summary>
    static unsafe class SoloPackHook
    {
        // Delay after SoloClear closes so SoloSelectChapterViewController can finish its chapter-unlock animation
        // and restore UI input before CardPackOpenViewController is pushed on top.
        const int OpenDelayMs = 1500;
        const int RetryDelayMs = 300;

        delegate void Del_SoloClearRemove(IntPtr thisPtr);
        static Hook<Del_SoloClearRemove> hookSoloClearRemove;

        static IL2Class classSoloSelectChapter;
        static IL2Method methodLaunchResultOnSuccess;
        static IL2Method methodCardPackOpen;

        static bool pendingCheck;
        static DateTime pendingReadyAt = DateTime.MinValue;

        static SoloPackHook()
        {
            if (Program.IsLive)
            {
                return;
            }

            IL2Assembly assembly = Assembler.GetAssembly("Assembly-CSharp");
            if (assembly == null)
            {
                return;
            }

            classSoloSelectChapter = assembly.GetClass("SoloSelectChapterViewController", "YgomGame.Solo");

            IL2Class soloClearClass = assembly.GetClass("SoloClearViewController", "YgomGame.Solo");
            if (soloClearClass != null)
            {
                IL2Method mRemove = soloClearClass.GetMethod("NotificationStackRemove");
                if (mRemove != null)
                {
                    hookSoloClearRemove = new Hook<Del_SoloClearRemove>(SoloClearRemoveHook, mRemove);
                }
            }

            IL2Class shopPurchaseClass = assembly.GetClass("ShopPurchase", "YgomGame.Shop");
            if (shopPurchaseClass != null)
            {
                methodLaunchResultOnSuccess = shopPurchaseClass.GetMethod("LaunchResultOnSuccess");
            }

            IL2Class cardPackOpenClass = assembly.GetClass("CardPackOpenViewController", "YgomGame.CardPack.Open");
            if (cardPackOpenClass != null)
            {
                methodCardPackOpen = cardPackOpenClass.GetMethod("Open", x => x.GetParameters().Length == 2);
            }
        }

        static void SoloClearRemoveHook(IntPtr thisPtr)
        {
            hookSoloClearRemove.Original(thisPtr);

            if (Program.IsLive || !YgomSystem.Utility.ClientWork.GetByJsonPath<csbool>("$.Solo.Result.open_pack"))
            {
                return;
            }

            // Reset the delay on each SoloClear close (Goal chapters show COMPLETE followed immediately by GOAL).
            pendingCheck = true;
            pendingReadyAt = DateTime.UtcNow.AddMilliseconds(OpenDelayMs);
        }

        public static void Update()
        {
            if (Program.IsLive || !pendingCheck || DateTime.UtcNow < pendingReadyAt)
            {
                return;
            }

            if (!YgomSystem.Utility.ClientWork.GetByJsonPath<csbool>("$.Solo.Result.open_pack"))
            {
                pendingCheck = false;
                return;
            }

            IntPtr manager = YgomGame.Menu.ContentViewControllerManager.GetManager();
            IntPtr topVc = manager != IntPtr.Zero ? YgomSystem.UI.ViewControllerManager.GetStackTopViewController(manager) : IntPtr.Zero;
            if (topVc == IntPtr.Zero)
            {
                return;
            }
            if (classSoloSelectChapter != null && Import.Object.il2cpp_object_get_class(topVc) != classSoloSelectChapter.ptr)
            {
                // Keep waiting while another SoloClear (GOAL) or reward dialog is still on top.
                pendingReadyAt = DateTime.UtcNow.AddMilliseconds(RetryDelayMs);
                return;
            }

            pendingCheck = false;
            YgomSystem.Utility.ClientWork.DeleteByJsonPath("Solo.Result.open_pack");

            bool launched = false;
            if (methodLaunchResultOnSuccess != null)
            {
                IL2Object res = methodLaunchResultOnSuccess.Invoke(new IntPtr[] { IntPtr.Zero, IntPtr.Zero });
                launched = res != null && res.GetValueRef<bool>();
            }
            if (!launched && methodCardPackOpen != null)
            {
                methodCardPackOpen.Invoke(new IntPtr[] { IntPtr.Zero, IntPtr.Zero });
            }
        }
    }
}
