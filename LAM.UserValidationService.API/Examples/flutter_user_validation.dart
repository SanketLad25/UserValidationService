import 'dart:convert';
import 'package:http/http.dart' as http;
import 'package:signalr_netcore/signalr_client.dart';

class UserValidationProgress {
  final String jobId;
  final int totalRecords;
  final int processedRecords;
  final int successfulRecords;
  final int failedRecords;
  final int pendingRecords;
  final int processingPercentage;
  final String? currentDomain;
  final String jobStatus;

  UserValidationProgress.fromJson(Map<String, dynamic> json)
      : jobId = json['jobId'] as String,
        totalRecords = json['totalRecords'] as int,
        processedRecords = json['processedRecords'] as int,
        successfulRecords = json['successfulRecords'] as int,
        failedRecords = json['failedRecords'] as int,
        pendingRecords = json['pendingRecords'] as int,
        processingPercentage = json['processingPercentage'] as int,
        currentDomain = json['currentDomain'] as String?,
        jobStatus = json['jobStatus'] as String;
}

Future<String> startValidation({
  required String apiBaseUrl,
  required int uvSub,
  required String accessToken,
}) async {
  final response = await http.post(
    Uri.parse('$apiBaseUrl/api/UserValidation/Start'),
    headers: {
      'Authorization': 'Bearer $accessToken',
      'Content-Type': 'application/json',
    },
    body: jsonEncode({'uvSub': uvSub}),
  );

  if (response.statusCode != 202) {
    throw Exception('Start failed: ${response.body}');
  }

  final body = jsonDecode(response.body) as Map<String, dynamic>;
  return body['jobId'] as String;
}

HubConnection createProgressConnection({
  required String apiBaseUrl,
  required String accessToken,
}) {
  final connection = HubConnectionBuilder()
      .withUrl(
        '$apiBaseUrl/hubs/user-validation',
        HttpConnectionOptions(
          accessTokenFactory: () async => accessToken,
        ),
      )
      .withAutomaticReconnect()
      .build();

  return connection;
}

Future<UserValidationProgress> getStatus({
  required String apiBaseUrl,
  required String jobId,
  required String accessToken,
}) async {
  final response = await http.get(
    Uri.parse('$apiBaseUrl/api/UserValidation/Status/$jobId'),
    headers: {'Authorization': 'Bearer $accessToken'},
  );

  if (response.statusCode != 200) {
    throw Exception('Status failed: ${response.body}');
  }

  return UserValidationProgress.fromJson(
    jsonDecode(response.body) as Map<String, dynamic>,
  );
}
