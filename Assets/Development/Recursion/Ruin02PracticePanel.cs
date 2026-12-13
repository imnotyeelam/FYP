using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Fyp.Development.Recursion
{
    public sealed class Ruin02PracticePanel : MonoBehaviour
    {
        public RecursionPanelView details;
        public TMP_Text question,feedback;
        [UnityEngine.Tooltip("Optional UI-C4 feedback backdrop; tinted by the shared theme.")]
        public UnityEngine.UI.Image feedbackBox;
        public TMP_InputField input;
        public Button submit;
        Ruin02PracticeController controller;
        bool continueWasShown;

        public void Bind(Ruin02PracticeController owner)
        {
            controller=owner;details.Disconnect();
            details.closeButton.onClick.AddListener(Close);
            submit.onClick.AddListener(Submit);
            details.nextButton.onClick.AddListener(ContinueCallDown);
            input.onSubmit.AddListener(SubmitText);
        }
        void Close()=>controller.Close();
        void Submit()=>controller.Submit(input.text);
        void SubmitText(string value){if(controller.CanSubmit)controller.Submit(value);}
        void ContinueCallDown()=>controller.ContinueCallDown();

        public void Present()
        {
            if(controller==null)return;
            var session=controller.Session;
            var step=session.Current;
            var trace=session.Lesson.Trace;
            details.title.text=session.Complete?"Ruin II | Ritual Complete":"Ruin II | Seal the Magic";
            var code=new StringBuilder(details.CodeOpen);
            for(int i=0;i<trace.Code.Count;i++)
            {
                string line=(i+1)+" "+trace.Code[i];
                code.AppendLine(i==step.ActiveLine?details.ActiveLineOpen+"<b>>"+line+"</b></color>":" "+line);
            }
            details.code.text=code+details.CodeClose;
            details.state.text=step.Phase+" | n = "+(step.Parameter.HasValue?step.Parameter.ToString():"--")+
                " | absorbMagic: "+step.ActionCount+" / 4";
            // The top explanation line is not shown: the stack, code highlight and question already convey it.
            if(details.explanation!=null && details.explanation.gameObject.activeSelf)details.explanation.gameObject.SetActive(false);
            details.emptyStack.gameObject.SetActive(step.Frames.Count==0);
            for(int row=0;row<details.frameLabels.Length;row++)
            {
                bool visible=row<step.Frames.Count;
                details.frameBackgrounds[row].gameObject.SetActive(visible);
                if(!visible)continue;
                int n=step.Frames[step.Frames.Count-1-row];
                details.frameLabels[row].text="sealMagic("+n+")"+(row==0?" [active]":" [waiting]");
                details.StyleFrame(row);
            }
            bool continueCallDown=controller.CanContinueCallDown;
            question.text=session.Complete?"The call stack is empty. The ritual is solved.":
                continueCallDown?"Observe the call stack, then continue to the next call.":
                session.Advancing?"Watch the current execution range.":session.Question.Prompt;
            feedback.text=controller.Feedback;
            details.StyleFeedback(feedback,feedbackBox,controller.Incorrect?(controller.LastFeedbackSource==Ruin02FeedbackSource.LiveAI||controller.LastFeedbackSource==Ruin02FeedbackSource.Pending?2:1):0);
            details.progress.text="Decision "+session.QuestionNumber+" / 6 | Checkpoint "+(session.Index+1)+" / "+trace.Steps.Count;
            input.interactable=controller.CanSubmit;
            submit.interactable=controller.CanSubmit && !string.IsNullOrWhiteSpace(input.text);
            input.gameObject.SetActive(!session.Complete && !continueCallDown);
            submit.gameObject.SetActive(!session.Complete && !continueCallDown);
            details.nextButton.gameObject.SetActive(continueCallDown);
            if(continueCallDown)
            {
                details.nextButton.interactable=true;
                var label=details.nextButton.GetComponentInChildren<TMP_Text>();
                if(label!=null)label.text="Continue";
                // Playtest feedback: draw the eye once when Continue first becomes available (two gentle pulses).
                if(!continueWasShown)Fyp.Development.UI.FypUiGlowPulse.Play(details.nextButton.image);
            }
            continueWasShown=continueCallDown;
        }
        void Update(){if(controller!=null && submit.gameObject.activeSelf)submit.interactable=controller.CanSubmit && !string.IsNullOrWhiteSpace(input.text);}
        void OnDestroy()
        {
            if(details!=null && details.closeButton!=null)details.closeButton.onClick.RemoveListener(Close);
            if(submit!=null)submit.onClick.RemoveListener(Submit);
            if(details!=null && details.nextButton!=null)details.nextButton.onClick.RemoveListener(ContinueCallDown);
            if(input!=null)input.onSubmit.RemoveListener(SubmitText);
        }
    }
}
