namespace MiniRag.Core.Constants;

public static class ResponseSignal
{
    public const string FileValidatedSuccess = "file_validate_successfully";
    public const string FileTypeNotSupported = "file_type_not_supported";
    public const string FileSizeExceeded = "file_size_exceeded";
    public const string FileUploadSuccess = "file_upload_success";
    public const string FileUploadFailed = "file_upload_failed";
    public const string ProcessingSuccess = "processing_success";
    public const string ProcessingFailed = "processing_failed";
    public const string NoFilesError = "not_found_files";
    public const string FileIdError = "no_file_found_with_this_id";
    public const string ProjectNotFoundError = "project_not_found";
    public const string ProjectDeleted = "project_deleted";
    public const string AssetDeleted = "asset_deleted";
    public const string ChunksReset = "chunks_reset";
    public const string InsertIntoVectorDbError = "insert_into_vectordb_error";
    public const string InsertIntoVectorDbSuccess = "insert_into_vectordb_success";
    public const string VectorDbCollectionRetrieved = "vectordb_collection_retrieved";
    public const string VectorDbSearchError = "vectordb_search_error";
    public const string VectorDbSearchSuccess = "vectordb_search_success";
    public const string RagAnswerError = "rag_answer_error";
    public const string RagAnswerSuccess = "rag_answer_success";
    public const string DataPushTaskReady = "data_push_task_ready";
    public const string ProcessAndPushWorkflowReady = "process_and_push_workflow_ready";
    public const string AccessDenied = "access_denied";
    public const string InvalidCredentials = "invalid_credentials";
    public const string AccountLockedOut = "account_locked_out";
    public const string RegisterSuccess = "register_success";
    public const string RegisterFailed = "register_failed";
    public const string LoginSuccess = "login_success";
    public const string LogoutSuccess = "logout_success";
    public const string MissingCredentials = "missing_credentials";
    public const string Unauthorized = "unauthorized";
    public const string TokenRefreshed = "token_refreshed";
    public const string SessionExpired = "session_expired";
    public const string TokenRevoked = "token_revoked";
}
