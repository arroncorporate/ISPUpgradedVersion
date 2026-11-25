// Shared file selection validation. Actual upload needs a configured backend endpoint.
window.PortalFileUpload = {
  validate(inputId) {
    const input = document.getElementById(inputId);
    const file = input?.files?.[0];
    PortalValidation.allowedFile(file);
    return file || null;
  }
};
