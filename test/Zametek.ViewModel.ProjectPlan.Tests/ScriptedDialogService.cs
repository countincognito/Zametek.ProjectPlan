using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Zametek.Contract.ProjectPlan;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// A dialog service that remembers what it was asked to show, and answers as it was told to: what the user would choose in the
    /// dialogs that open a file, save a file and ask a question.
    /// </summary>
    internal sealed class ScriptedDialogService
        : IDialogService
    {
        public List<(string Title, string Header, string Message)> Errors { get; } = [];

        public List<string> Questions { get; } = [];

        /// <summary>The questions with named choices, each with its choices.</summary>
        public List<(string Title, string Message, IReadOnlyList<string> Choices)> Choices { get; } = [];

        /// <summary>The answers to the questions with named choices, in their order. With no answer left, the user closes the dialog.</summary>
        public Queue<int> ChoiceAnswers { get; } = [];

        /// <summary>
        /// What the user does in the dialogs that edit something, in their order: each one gets what the dialog shows, changes it,
        /// and says if the user chose OK. With none left, the user cancels the dialog.
        /// </summary>
        public Queue<Func<object, bool>> ContextAnswers { get; } = [];

        public List<(string Name, string Directory, IList<IFileFilter> Filters)> SaveDialogs { get; } = [];

        /// <summary>The answer to a question.</summary>
        public bool WantsReport { get; set; } = true;

        /// <summary>The file that the dialog that saves a file gives, or null when the user cancels it.</summary>
        public string? SaveFilename { get; set; }

        /// <summary>The file that the dialog that opens a file gives, or null when the user cancels it.</summary>
        public string? OpenFilename { get; set; }

        /// <summary>When a test sets this, the dialog that opens a file stays open until the test completes it.</summary>
        public TaskCompletionSource<string?>? OpenFileGate { get; set; }

        /// <summary>When a test sets this, the dialog that saves a file stays open until the test completes it.</summary>
        public TaskCompletionSource<string?>? SaveFileGate { get; set; }

        /// <summary>When a test sets this, a question stays open until the test completes it.</summary>
        public TaskCompletionSource<bool>? ConfirmationGate { get; set; }

        /// <summary>When a test sets this, a dialog that gives information stays open until the test completes it.</summary>
        public TaskCompletionSource? InfoGate { get; set; }

        public object Parent { set { } }

        public Task ShowNotificationAsync(string title, string header, string message) => Task.CompletedTask;

        public Task ShowErrorAsync(string title, string header, string message)
        {
            Errors.Add((title, header, message));
            return Task.CompletedTask;
        }

        public Task ShowWarningAsync(string title, string header, string message) => Task.CompletedTask;

        public Task ShowInfoAsync(string title, string header, string message, bool showMainPageLink = false) => InfoGate?.Task ?? Task.CompletedTask;

        public Task ShowInfoAsync(string title, string header, string message, double height, double width, bool showMainPageLink = false) => InfoGate?.Task ?? Task.CompletedTask;

        public Task<bool> ShowContextAsync(string title, string header, string message, object context) =>
            Task.FromResult(ContextAnswers.TryDequeue(out Func<object, bool>? answer) && answer(context));

        public Task<bool> ShowContextAsync(string title, string header, string message, object context, double height, double width) => Task.FromResult(false);

        public Task<bool> ShowConfirmationAsync(string title, string header, string message)
        {
            Questions.Add(message);
            return ConfirmationGate?.Task ?? Task.FromResult(WantsReport);
        }

        public Task<int> ShowChoiceAsync(string title, string header, string message, IReadOnlyList<string> choices)
        {
            Choices.Add((title, message, choices));
            return Task.FromResult(ChoiceAnswers.TryDequeue(out int answer) ? answer : -1);
        }

        public Task<string?> ShowOpenFileDialogAsync(string initialDirectory, IList<IFileFilter> fileFilters) => OpenFileGate?.Task ?? Task.FromResult(OpenFilename);

        public Task<string?> ShowSaveFileDialogAsync(string initialFilename, string initialDirectory, IList<IFileFilter> fileFilters)
        {
            SaveDialogs.Add((initialFilename, initialDirectory, fileFilters));
            return SaveFileGate?.Task ?? Task.FromResult(SaveFilename);
        }
    }
}
