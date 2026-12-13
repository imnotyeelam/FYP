using System;
using System.Text;
using TMPro;
using UnityEngine;

namespace Fyp.Development.Recursion
{
    public sealed class BridgePracticePanel : MonoBehaviour
    {
        public RecursionPanelView details;
        public TMP_Text question,feedback;
        [UnityEngine.Tooltip("Optional UI-C4 feedback backdrop; tinted by the shared theme.")]
        public UnityEngine.UI.Image feedbackBox;
        public UnityEngine.UI.Button[] answers;
        public TMP_Text[] answerLabels;
        public UnityEngine.UI.Button submit;
        BridgePracticeController controller;
        string boundQuestion;
        public void Bind(BridgePracticeController owner)
        {
            controller=owner;details.Disconnect();
            details.closeButton.onClick.AddListener(Close);
            submit.onClick.AddListener(Submit);
        }
        void Close()=>controller.Close();
        void Submit()=>controller.SubmitSelected();
        public void Present()
        {
            var step=controller.Current;var trace=controller.Trace;
            details.title.text=controller.IsComplete?"Ruin I | Bridge Restored":"Ruin I | Cast a Recursive Spell";
            var code=new StringBuilder(details.CodeOpen);
            for(int i=0;i<trace.Code.Count;i++)
            {
                string line=(i+1)+" "+trace.Code[i];
                code.AppendLine(i==step.ActiveLine?details.ActiveLineOpen+"<b>>"+line+"</b></color>":" "+line);
            }
            details.code.text=code+details.CodeClose;
            details.state.text=step.Phase+" | n = "+(step.Parameter.HasValue?step.Parameter.ToString():"--")+"\nplaceStone actions: "+step.ActionCount+" / 3";
            details.explanation.text=step.Explanation;
            details.emptyStack.gameObject.SetActive(step.Frames.Count==0);
            for(int row=0;row<details.frameLabels.Length;row++)
            {
                bool visible=row<step.Frames.Count;details.frameBackgrounds[row].gameObject.SetActive(visible);if(!visible)continue;
                int n=step.Frames[step.Frames.Count-1-row];var block=details.frameBackgrounds[row].GetComponent<CallStackBlock>();
                if(block!=null)block.Initialize(trace.FunctionName,n);else details.frameLabels[row].text=trace.FunctionName+"("+n+")";
                details.frameLabels[row].text+=row==0?" ["+step.Phase+"]":" [waiting]";
                details.StyleFrame(row);
            }
            var q=controller.CurrentDecision;
            question.text=controller.IsComplete?"Bridge Restored — all calls have returned.":controller.ClosePending?"Closing after the current island safely settles...":q!=null?q.Prompt:"Watch the call stack unwind.";
            feedback.text=controller.Feedback;
            details.StyleFeedback(feedback,feedbackBox,controller.LastAnswerIncorrect?1:0);
            details.progress.text="Decision "+controller.DecisionNumber+" / 6 | Checkpoint "+(controller.CheckpointIndex+1)+" / 22"+(controller.IsBusy?" | Resolving...":"");
            string id=q==null?"":q.Id;
            if(boundQuestion!=id)
            {
                boundQuestion=id;
                for(int i=0;i<answers.Length;i++)
                {
                    answers[i].onClick.RemoveAllListeners();
                    if(q!=null && i<q.Answers.Count)
                    {
                        string questionId=q.Id,answerId=Shown(q,i).Id;
                        answers[i].onClick.AddListener(()=>controller.SelectAnswer(questionId,answerId));
                    }
                }
            }
            for(int i=0;i<answers.Length;i++)
            {
                bool visible=q!=null && !controller.IsComplete && i<q.Answers.Count;
                answers[i].gameObject.SetActive(visible);if(!visible)continue;
                answerLabels[i].text=Shown(q,i).Text;answers[i].interactable=controller.CanSubmit;
                bool selected=controller.SelectedAnswerId==Shown(q,i).Id;
                ((UnityEngine.UI.Image)answers[i].targetGraphic).color=details.useFypTheme?(selected?Fyp.Development.UI.FypUiTheme.GoldGlow:Color.white):selected?new Color(.2f,.5f,.57f):new Color(.14f,.23f,.31f);
            }
            submit.interactable=controller.CanSubmit && !string.IsNullOrEmpty(controller.SelectedAnswerId);
            submit.gameObject.SetActive(!controller.IsComplete);
        }
        // Playtest fix: answer options are shuffled per question (Fisher-Yates) once per adventure. The order is kept
        // in this scene instance, so retries and reopening reuse it; Replay / Main Menu reload the scene for a new order.
        // Buttons submit the answer's Id, never the displayed index, so validation, feedback and AI are unaffected.
        readonly System.Collections.Generic.Dictionary<string,int[]> answerOrder=new System.Collections.Generic.Dictionary<string,int[]>();
        PracticeAnswer Shown(PracticeDecision q,int slot)
        {
            if(!answerOrder.TryGetValue(q.Id,out var order) || order.Length!=q.Answers.Count)
            {
                order=new int[q.Answers.Count];
                for(int k=0;k<order.Length;k++)order[k]=k;
                for(int k=order.Length-1;k>0;k--){int j=UnityEngine.Random.Range(0,k+1);int t=order[k];order[k]=order[j];order[j]=t;}
                answerOrder[q.Id]=order;
            }
            return q.Answers[order[slot]];
        }
        void OnDestroy()
        {
            if(details!=null && details.closeButton!=null)details.closeButton.onClick.RemoveListener(Close);
            if(submit!=null)submit.onClick.RemoveListener(Submit);
        }
    }
}
