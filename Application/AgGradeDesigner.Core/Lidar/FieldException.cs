namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// A problem the user can act on. Its message is written to be shown on screen as is.
    /// </summary>
    public class FieldException : Exception
    {
        /// <summary>
        /// Creates the exception
        /// </summary>
        /// <param name="Message">Text to show to the user</param>
        public FieldException
            (
            string Message
            )
            : base(Message)
        {
        }

        /// <summary>
        /// Creates the exception with the underlying cause attached
        /// </summary>
        /// <param name="Message">Text to show to the user</param>
        /// <param name="InnerException">Original failure</param>
        public FieldException
            (
            string Message,
            Exception InnerException
            )
            : base(Message, InnerException)
        {
        }
    }
}
