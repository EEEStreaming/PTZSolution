namespace PTZPadController.BusinessLayer
{
    /// <summary>
    /// Pan/tilt with the mouse, like a virtual joystick: the button is pressed, the offset of the cursor from the
    /// press point gives the direction and the speed, the release stops the camera.
    /// </summary>
    public interface IMouseHandler
    {
        /// <summary>True between <see cref="Start"/> and <see cref="Stop"/>.</summary>
        bool IsActive { get; }

        /// <summary>The button is pressed: the cursor position becomes the center (no move).</summary>
        void Start();

        /// <summary>
        /// The cursor is at (<paramref name="offsetX"/>, <paramref name="offsetY"/>) pixels from the press point
        /// (screen axes: Y goes down). <paramref name="lockAxis"/> (Shift) keeps the move on the first axis used,
        /// <paramref name="fine"/> (Ctrl) makes it slower. A command is sent only when the direction or the speed changes.
        /// </summary>
        void Move(double offsetX, double offsetY, bool lockAxis, bool fine);

        /// <summary>The button is released or the mouse capture is lost: stops the camera.</summary>
        void Stop();
    }
}
